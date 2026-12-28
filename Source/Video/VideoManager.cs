using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;
using Path = System.IO.Path;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// Handles the host's commands for videos. They arrive on messaging threads, but textures only change on the main thread
/// </summary>
public class VideoManager
{
    private const string EngineName = "libVLC";

    private class Video
    {
        public int Id;
        public VideoTexture Texture;
        public VideoPlayer Player;
        public volatile bool Loaded;
    }

    /// <summary>
    /// Folder of the Resonite installation, which has libVLC
    /// </summary>
    public string ResonitePath;
    private string LibVlcFolder => Path.Combine(ResonitePath ?? "", "Renderer", "Renderite.Renderer_Data", "Plugins", "x86_64");

    private readonly ConcurrentDictionary<int, Lazy<Video>> _videos = new();
    private readonly ConcurrentQueue<Action> _mainThread = new();
    /// <summary>
    /// The host doesn't mix up players of removed videos with new ones, but they can still take a while to stop
    /// </summary>
    private readonly ConcurrentQueue<VideoPlayer> _stopping = new();
    private readonly List<VideoTextureClockErrorState> _clockErrors = [];

    //materials can use one before it's loaded
    private Video GetVideo(int id) => _videos.GetOrAdd(id, _ => new Lazy<Video>(() => new Video { Id = id, Texture = new VideoTexture() })).Value;
    public TextureEntry Get(int id) => GetVideo(id).Texture;

    //the player's threads can outlive godot, so they don't print by themselves
    private void Log(string message) => _mainThread.Enqueue(() => GD.Print(message));

    public void Handle(VideoTextureLoad command)
    {
        var video = GetVideo(command.assetId);
        if (video.Player is not null)
        {
            Log($"Video {command.assetId} is already loading");
            return;
        }
        video.Texture.LikeUnityPlayer = string.IsNullOrEmpty(command.additionalSource) && !EngineName.Equals(command.overrideEngine, StringComparison.OrdinalIgnoreCase);
        video.Player = new VideoPlayer(LibVlcFolder, command.source, command.additionalSource, command.audioSystemSampleRate, player => OnLoaded(video, player), Log);
    }
    private static void OnLoaded(Video video, VideoPlayer player)
    {
        video.Player = player;
        var likeUnityPlayer = video.Texture.LikeUnityPlayer;
        //the host adds the index of a track to the settings of a video, so it has to be the same as in unity. only libVLC has an
        //entry for no sound there
        var tracks = player.AudioTracks.Skip(likeUnityPlayer ? 1 : 0).Select((track, index) => new VideoAudioTrack
        {
            index = index,
            channelCount = 2,
            sampleRate = player.SampleRate,
            name = likeUnityPlayer ? null : track.name,
        }).ToList();
        video.Loaded = true;
        RendererManager.Instance.BackgroundMessagingManager.SendCommand(new VideoTextureReady
        {
            assetId = video.Id,
            length = player.Length,
            size = VideoTexture.GetSize(player, likeUnityPlayer).ToRenderite(),
            hasAlpha = false,
            audioTracks = tracks,
            playbackEngine = EngineName,
            instanceChanged = true,
        });
    }

    public void Handle(VideoTextureUpdate command) =>
        //the position is from when the command was read
        GetPlayer(command.assetId)?.Update(command.AdjustedPosition, command.play, command.loop);
    public void Handle(VideoTextureProperties command)
    {
        var texture = GetVideo(command.assetId).Texture;
        const TextureFlags sampling = TextureFlags.Filter | TextureFlags.UWrap | TextureFlags.VWrap;
        var flags = (texture.Flags & ~sampling) | EnumHelpers.Convert(command.filterMode, command.wrapU, command.wrapV);
        if (texture.Flags == flags) return;
        texture.Flags = flags;
        texture.InvokeFlagsChanged();
    }
    public void Handle(VideoTextureStartAudioTrack command)
    {
        if (!_videos.TryGetValue(command.assetId, out var video)) return;
        var track = command.audioTrackIndex + (video.Value.Texture.LikeUnityPlayer ? 1 : 0);
        video.Value.Player?.StartAudio(track, command.queueName, command.queueCapacity);
    }
    public void Handle(UnloadVideoTexture command)
    {
        if (!_videos.TryRemove(command.assetId, out var removed)) return;
        var video = removed.Value;
        if (video.Player is not null)
        {
            video.Player.Dispose();
            _stopping.Enqueue(video.Player);
        }
        _mainThread.Enqueue(video.Texture.Free);
    }
    private VideoPlayer GetPlayer(int id) => _videos.TryGetValue(id, out var video) && video.Value.Loaded ? video.Value.Player : null;

    /// <summary>
    /// Shows the newest pictures. Main thread
    /// </summary>
    public void Process(FrameStartData data)
    {
        while (_mainThread.TryDequeue(out var action)) action();
        while (_stopping.TryPeek(out var player) && player.WaitUntilFinished(TimeSpan.Zero)) _stopping.TryDequeue(out _);

        _clockErrors.Clear();
        foreach (var (id, entry) in _videos)
        {
            var video = entry.Value;
            if (!video.Loaded) continue;
            if (video.Texture.Update(video.Player) && video.Texture.Uploads > 1)
                RendererManager.Instance.BackgroundMessagingManager.SendCommand(new VideoTextureChanged { assetId = id });
            if (video.Player.TakeClockError() is { } error) _clockErrors.Add(new VideoTextureClockErrorState { assetId = id, currentClockError = error });
        }
        data.videoClockErrors = _clockErrors;
    }

    /// <summary>
    /// Stops all videos, and waits a moment for VLC to finish
    /// </summary>
    public void Stop()
    {
        foreach (var video in _videos.Values)
        {
            if (video.Value.Player is not { } player) continue;
            player.Dispose();
            _stopping.Enqueue(player);
        }
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (_stopping.TryDequeue(out var player))
        {
            var left = TimeSpan.FromSeconds(3) - timeout.Elapsed;
            player.WaitUntilFinished(left > TimeSpan.Zero ? left : TimeSpan.Zero);
        }
    }
}
