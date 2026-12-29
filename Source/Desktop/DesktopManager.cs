using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Godot;
using Godot.Collections;
using Renderite.Godot.Source.Video;
using Renderite.Shared;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Desktop;

/// <summary>
/// Shows what's on the displays, like in the desktop tab of the dash. A display is only captured while a texture uses it, the host
/// unloads those that nobody sees. The colors and orientation are the same as in unity: not rotated, the host does that. The cursor
/// isn't included there either
/// </summary>
public class DesktopManager
{
    /// <summary>
    /// If everything changes all the time it's spread over several frames, but this many complete pictures per second should arrive
    /// </summary>
    private const double MinimumRate = 30;
    private const int MinimumBytesPerFrame = 4 << 20;

    private class Texture : StreamedTexture
    {
        public int DisplayIndex = -1;
        public Screen Screen;
        public bool Answered;
    }
    private class Screen
    {
        public string Name;
        public DesktopCapture Capture;
        public int Users;

        public int Width;
        public int Height;
        public int Pitch;
        public Rid Buffer;
        public Rid Output;
        public Rid Uniforms;
        public int UploadedRows;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Parameters
    {
        public int Width;
        public int Height;
        public int RowLength;
        public int FirstRow;
    }

    private DisplayList _displays;
    private readonly ConcurrentDictionary<int, Lazy<Texture>> _textures = new();
    private readonly System.Collections.Generic.Dictionary<string, Screen> _screens = new();
    private readonly List<DesktopCapture> _stopping = [];
    private readonly ConcurrentQueue<Action> _mainThread = new();
    private static RenderingDevice Device => RenderingServer.GetRenderingDevice();
    private Rid _shader;
    private Rid _pipeline;

    private void Log(string message) => _mainThread.Enqueue(() => GD.Print(message));

    private Texture GetTexture(int id) => _textures.GetOrAdd(id, _ => new Lazy<Texture>(() => new Texture())).Value;
    public TextureEntry Get(int id) => GetTexture(id);

    public void Handle(SetDesktopTextureProperties command)
    {
        var texture = GetTexture(command.assetId);
        var (id, index) = (command.assetId, command.displayIndex);
        _mainThread.Enqueue(() =>
        {
            texture.DisplayIndex = index;
            texture.Answered = false;
            Assign(texture);
            //the host waits for an answer, and gets another one when the size is known
            SendSize(id, texture);
        });
    }
    public void Handle(UnloadDesktopTexture command)
    {
        if (!_textures.TryRemove(command.assetId, out var texture)) return;
        _mainThread.Enqueue(() =>
        {
            SetScreen(texture.Value, null);
            texture.Value.Free();
        });
    }
    private static void SendSize(int id, Texture texture)
    {
        texture.Answered = texture.Width > 0;
        RendererManager.Instance.BackgroundMessagingManager.SendCommand(new DesktopTexturePropertiesUpdate { assetId = id, size = new RenderVector2i(texture.Width, texture.Height) });
    }

    /// <summary>
    /// Main thread
    /// </summary>
    public void Process(InputState input, double delta)
    {
        _displays ??= new DisplayList(Log);
        while (_mainThread.TryDequeue(out var action)) action();
        _stopping.RemoveAll(capture => capture.WaitUntilFinished(TimeSpan.Zero));

        var states = input.displays ??= [];
        states.Clear();
        foreach (var display in _displays.Displays) states.Add(display.State);

        if (_textures.IsEmpty) return;
        foreach (var texture in _textures.Values) Assign(texture.Value); //displays can come and go
        foreach (var screen in _screens.Values) Upload(screen, delta);
        foreach (var (id, texture) in _textures)
        {
            if (!texture.Value.Answered && texture.Value.Width > 0) SendSize(id, texture.Value);
        }
    }

    private void Assign(Texture texture)
    {
        var displays = _displays.Displays;
        var name = texture.DisplayIndex >= 0 && texture.DisplayIndex < displays.Count ? displays[texture.DisplayIndex].Name : null;
        if (texture.Screen?.Name == name) return;
        Screen screen = null;
        if (name is not null && !_screens.TryGetValue(name, out screen))
            _screens[name] = screen = new Screen { Name = name, Capture = new DesktopCapture(name, Log) };
        SetScreen(texture, screen);
    }
    private void SetScreen(Texture texture, Screen screen)
    {
        var last = texture.Screen;
        texture.Screen = screen;
        if (screen is not null) screen.Users++;
        if (screen is { Width: > 0 }) texture.Show(screen.Output, screen.Width, screen.Height);
        else texture.ShowNothing();
        texture.Answered = false;

        if (last is null || --last.Users > 0) return;
        _screens.Remove(last.Name);
        last.Capture.Dispose();
        _stopping.Add(last.Capture);
        Free(last);
    }

    private void Upload(Screen screen, double delta)
    {
        if (!screen.Capture.TryBeginRead(out var picture)) return;
        if (picture.Width != screen.Width || picture.Height != screen.Height || picture.Pitch != screen.Pitch) Create(screen, picture);

        var bytes = (int)Math.Max(MinimumBytesPerFrame, (double)picture.Pitch * picture.Height * MinimumRate * Math.Min(delta, 0.1));
        var start = picture.ChangedStart + screen.UploadedRows;
        var rows = Math.Min(picture.ChangedEnd - start, Math.Max(1, bytes / picture.Pitch));
        unsafe
        {
            var data = new ReadOnlySpan<byte>((byte*)picture.Data + (long)start * picture.Pitch, rows * picture.Pitch);
            Device.BufferUpdate(screen.Buffer, (uint)(start * picture.Pitch), (uint)data.Length, data);
        }
        screen.UploadedRows += rows;
        if (start + rows < picture.ChangedEnd) return; //the texture only changes when everything is there

        screen.UploadedRows = 0;
        screen.Capture.EndRead();
        Convert(screen, picture.ChangedStart, picture.ChangedEnd);
        foreach (var texture in _textures.Values)
        {
            if (texture.Value.Screen == screen) texture.Value.Uploads++;
        }
    }

    private void Create(Screen screen, DesktopCapture.Picture picture)
    {
        var (oldBuffer, oldOutput) = (screen.Buffer, screen.Output);
        (screen.Width, screen.Height, screen.Pitch) = (picture.Width, picture.Height, picture.Pitch);
        screen.Buffer = Device.StorageBufferCreate((uint)(picture.Pitch * picture.Height));
        screen.Output = StreamedTexture.CreateOutput(picture.Width, picture.Height);
        foreach (var texture in _textures.Values)
        {
            if (texture.Value.Screen != screen) continue;
            texture.Value.Show(screen.Output, screen.Width, screen.Height);
            texture.Value.Answered = false;
        }
        if (oldBuffer.IsValid) Device.FreeRid(oldBuffer);
        if (oldOutput.IsValid) Device.FreeRid(oldOutput);

        if (!_pipeline.IsValid)
        {
            _shader = SafeCalls.Call(GD.Load<RDShaderFile>("res://Resources/Compute/DesktopToRgb.glsl").GetSpirV(), i => Device.ShaderCreateFromSpirV(i));
            _pipeline = Device.CreateComputePipeline(_shader);
        }
        var buffer = new RDUniform { UniformType = RenderingDevice.UniformType.StorageBuffer, Binding = 0 };
        buffer.AddId(screen.Buffer);
        var image = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 1 };
        image.AddId(screen.Output);
        screen.Uniforms = Device.CreateUniformSet([buffer, image], _shader, 0);
    }
    private static void Free(Screen screen)
    {
        if (screen.Buffer.IsValid) Device.FreeRid(screen.Buffer); //the uniform set goes with it
        if (screen.Output.IsValid) Device.FreeRid(screen.Output);
    }

    private void Convert(Screen screen, int start, int end)
    {
        var device = Device;
        var list = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(list, _pipeline);
        device.ComputeListBindUniformSet(list, screen.Uniforms, 0);
        var parameters = new Parameters { Width = screen.Width, Height = end, RowLength = screen.Pitch / 4, FirstRow = start };
        var data = MemoryMarshal.AsBytes(new ReadOnlySpan<Parameters>(in parameters));
        device.ComputeListSetPushConstant(list, data, (uint)data.Length);
        device.ComputeListDispatch(list, (uint)(screen.Width + 7) / 8, (uint)(end - start + 7) / 8, 1);
        device.ComputeListEnd();
    }

    public void Stop()
    {
        _displays?.Dispose();
        foreach (var screen in _screens.Values)
        {
            screen.Capture.Dispose();
            _stopping.Add(screen.Capture);
        }
        foreach (var capture in _stopping) capture.WaitUntilFinished(TimeSpan.FromSeconds(1));
    }
}
