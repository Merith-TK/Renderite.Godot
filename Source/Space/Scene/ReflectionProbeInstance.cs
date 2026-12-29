using System;
using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// A reflection probe of the host. What it shows is either an uploaded cubemap or rendered here (ProbeRenderer), see ReflectionProbes for who uses it
/// </summary>
public class ReflectionProbeInstance : SceneInstance
{
    private ReflectionProbeState _state;
    private bool _hasState;
    private static long _lastOrder;
    private readonly long _order = ++_lastOrder;
    private TextureEntry _uploaded;
    private ProbeCubemap _rendered;
    private bool _isRendering;
    private Action<bool> _nextRequest;
    private ulong _requestTime;
    private Action _whenFinished;
    private ulong _firstFrame;

    /// <summary>
    /// Changes with the content of the cubemap
    /// </summary>
    public int Version => _state.type is ReflectionProbeType.Baked ? _uploaded?.Uploads ?? 0 : _renderCount;
    private int _renderCount;
    public bool IsRealtime => _state.type is ReflectionProbeType.Realtime;
    /// <summary>
    /// Whether its content is about to change, which the host is told about afterwards
    /// </summary>
    public bool WillRenderAgain => IsRealtime || _isRendering || _nextRequest is not null;

    public void UpdateState(ReflectionProbeState state)
    {
        _state = state;
        _hasState = true;
    }

    /// <summary>
    /// Called every frame, after the host's update
    /// </summary>
    public void Update()
    {
        _uploaded = _state.type is ReflectionProbeType.Baked && _state.cubemapAssetId >= 0
            ? RendererManager.Instance.AssetManager.TextureManager.Cubemaps.GetValueOrDefault(_state.cubemapAssetId)
            : null;
        if (_whenFinished is { } finish && Engine.GetProcessFrames() - _firstFrame >= RenderFrames)
        {
            _whenFinished = null;
            finish();
        }
        if (!_isRendering && _nextRequest is { } request && CanStart)
        {
            _nextRequest = null;
            Render(request);
        }
        if (_hasState && IsRealtime && !_isRendering && Base.IsVisibleInTree()) Render(null);
    }

    /// <summary>
    /// Renders it once. If it's already being rendered it's done again afterwards, but only for the last request like in unity
    /// </summary>
    /// <param name="finished">Gets whether it worked</param>
    public void Request(Action<bool> finished)
    {
        _nextRequest = finished;
        _requestTime = Time.GetTicksMsec();
    }
    /// <summary>
    /// Things are invisible until their shaders have been compiled, which takes no time in unity. The host asks for a render when a world
    /// has just appeared, and then never again, so that has to wait until everything is there
    /// </summary>
    private bool CanStart
    {
        get
        {
            var time = Time.GetTicksMsec();
            return time - _requestTime > MaxWait || time - ShaderInstance.LastCompiled > 200;
        }
    }
    private const ulong MaxWait = 10000;

    /// <summary>
    /// How many frames unity takes for it. Realtime probes would cost more if they were faster
    /// </summary>
    private uint RenderFrames => _state.timeSlicingMode switch
    {
        ReflectionProbeTimeSlicingMode.AllFacesAtOnce => 9,
        ReflectionProbeTimeSlicingMode.IndividualFaces => 14,
        _ => 1,
    };

    private void Render(Action<bool> finished)
    {
        _isRendering = true;
        _firstFrame = Engine.GetProcessFrames();
        ProbeRenderer.Add(new ProbeRenderJob(Base, _state, _state.resolution, _state.HDR, GetTarget, result =>
        {
            if (!Initialized) return; //removed in the meantime
            if (result is not null) _renderCount++;
            _whenFinished = () =>
            {
                _isRendering = false;
                finished?.Invoke(result is not null);
            };
        }, []));
    }
    private ProbeCubemap GetTarget()
    {
        if (_rendered?.Size == _state.resolution) return _rendered;
        FreeLater(_rendered);
        return _rendered = new ProbeCubemap(_state.resolution);
    }

    /// <summary>
    /// Null if there's nothing to show
    /// </summary>
    public ProbeValues? Values
    {
        get
        {
            if (!_hasState || !Base.IsVisibleInTree()) return null;
            var texture = _state.type is ReflectionProbeType.Baked ? _uploaded is { Uploads: > 0 } ? _uploaded.Rid : new Rid() : _renderCount > 0 ? _rendered.Texture : new Rid();
            if (!texture.IsValid) return null;
            //the rotation and scale of the node don't matter
            var position = Base.GlobalPosition;
            var size = _state.boxSize.ToGodotLiteral();
            return new ProbeValues(texture, IsSrgb, new Aabb(position - size * 0.5f, size), position, _state.useBoxProjection, GetBrightness(_state.intensity), _state.importance, Mathf.Max(_state.blendDistance, 0f), _order);
        }
    }
    //unity converts it like a color, and uses a simpler formula above 1
    private static float GetBrightness(float intensity) => intensity > 1f ? Mathf.Pow(intensity, 2.2f) : new Color(Mathf.Max(intensity, 0f), 0f, 0f).SrgbToLinear().R;
    private bool IsSrgb => _uploaded is not null && (_uploaded.Flags & TextureFlags.Profile) == TextureFlags.ProfileSRGB;

    /// <summary>
    /// The cubemap for the rendering device, null if there isn't one yet
    /// </summary>
    public (Rid texture, int size, bool srgb, bool supported)? Source
    {
        get
        {
            if (_state.type is not ReflectionProbeType.Baked) return _renderCount > 0 ? (_rendered.Data, _rendered.Size, false, true) : null;
            if (_uploaded is not { Uploads: > 0 }) return null;
            //unity can only read these
            var supported = _uploaded.Format is TextureFormat.RGBA32 or TextureFormat.RGBAHalf or TextureFormat.RGBAFloat;
            return (RenderingServer.TextureGetRdTexture(_uploaded.Rid), _uploaded.Width, IsSrgb, supported);
        }
    }

    /// <summary>
    /// Renders it for the host, which waits for an answer in any case
    /// </summary>
    public void Bake(ReflectionProbeRenderTask task, TransformNode[] excluded)
    {
        //the task isn't valid anymore after this frame
        var (id, hdr, origins, data) = (task.renderTaskId, task.hdr, task.mipOrigins, task.resultData);
        var state = _state;
        state.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
        ProbeRenderer.Add(new ProbeRenderJob(Base, state, task.size, hdr, () => new ProbeCubemap(task.size), result =>
        {
            if (result is null) SendResult(id, false);
            else Read(result, id, hdr, origins, data);
        }, excluded));
    }
    private static void Read(ProbeCubemap cubemap, int id, bool hdr, List<List<int>> origins, SharedMemoryBufferDescriptor<byte> target)
    {
        var device = RenderingServer.GetRenderingDevice();
        var faces = 0;
        var success = true;
        for (var i = 0; i < 6; i++)
        {
            var face = i;
            void Write(byte[] data)
            {
                try
                {
                    success &= data.Length > 0;
                    if (data.Length > 0) WriteFace(data, cubemap.Size, hdr, origins[face], SharedMemoryAccessor.Instance.AccessData(target));
                }
                catch (Exception e)
                {
                    GD.PushError($"Reflection probe couldn't be sent: {e}");
                    success = false;
                }
                if (++faces < 6) return;
                FreeLater(cubemap);
                SendResult(id, success);
            }
            if (device.TextureGetDataAsync(cubemap.Data, (uint)face, Callable.From<byte[]>(Write)) != Error.Ok) Write([]);
        }
    }
    private static void WriteFace(byte[] data, int size, bool hdr, List<int> origins, Span<byte> target)
    {
        var start = 0;
        for (var i = 0; i < origins.Count && size > 0; i++, size /= 2)
        {
            var mip = data.AsSpan(start, size * size * 8);
            start += mip.Length;
            if (hdr)
            {
                mip.CopyTo(target[origins[i]..]);
                continue;
            }
            var halves = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Half>(mip);
            var bytes = target.Slice(origins[i], halves.Length);
            for (var j = 0; j < halves.Length; j++) bytes[j] = (byte)(Mathf.Clamp((float)halves[j], 0f, 1f) * 255f + 0.5f);
        }
    }
    public static void SendResult(int id, bool success) =>
        RendererManager.Instance.BackgroundMessagingManager.SendCommand(new ReflectionProbeRenderResult { renderTaskId = id, success = success });

    //materials use it until the end of the frame
    private static readonly Queue<ProbeCubemap> Freed = new();
    private static void FreeLater(ProbeCubemap cubemap)
    {
        if (cubemap is not null) Freed.Enqueue(cubemap);
    }
    /// <summary>
    /// Has to be called when the materials don't use the cubemaps of removed probes anymore
    /// </summary>
    public static void FreeUnused()
    {
        while (Freed.TryDequeue(out var cubemap)) cubemap.Free();
    }

    //it has nothing to show or hide itself
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        FreeLater(_rendered);
        _rendered = null;
        _renderCount = 0;
        _hasState = false;
        base.Cleanup();
    }
}
