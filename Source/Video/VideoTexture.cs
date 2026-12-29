using System;
using System.Runtime.InteropServices;
using Godot;
using Godot.Collections;
using Renderite.Godot.Source.Helpers;
using Orientation = Renderite.Godot.Source.Video.LibVlc.Orientation;

namespace Renderite.Godot.Source.Video;

/// <summary>
/// Texture of a video or desktop. Materials keep using its Rid, what's behind it changes with the size. Main thread only, except for
/// creating one
/// </summary>
public class StreamedTexture : TextureEntry
{
    protected static RenderingDevice Device => RenderingServer.GetRenderingDevice();

    public StreamedTexture()
    {
        Rid = CreateBlack();
        Flags = TextureFlags.ProfileSRGB | TextureFlags.FlipV | TextureFlags.FilterLinear;
        Format = Shared.TextureFormat.BGRA32;
    }
    private static Rid CreateBlack() => SafeCalls.CreateTexture(Image.CreateEmpty(4, 4, false, Image.Format.Rgb8));

    /// <summary>
    /// Makes a texture that compute shaders can write to
    /// </summary>
    public static Rid CreateOutput(int width, int height)
    {
        var format = new RDTextureFormat
        {
            Width = (uint)width,
            Height = (uint)height,
            Format = RenderingDevice.DataFormat.R8G8B8A8Unorm,
            UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.StorageBit | RenderingDevice.TextureUsageBits.CanCopyToBit,
        };
        //so materials can decode the colors
        format.AddShareableFormat(RenderingDevice.DataFormat.R8G8B8A8Unorm);
        format.AddShareableFormat(RenderingDevice.DataFormat.R8G8B8A8Srgb);
        var texture = Device.CreateTexture(format);
        Device.TextureClear(texture, Colors.Black, 0, 1, 0, 1); //the first picture can take several frames
        return texture;
    }

    /// <summary>
    /// The output has to exist until something else is shown or this is freed
    /// </summary>
    public void Show(Rid output, int width, int height)
    {
        TextureManager.Replace(this, RenderingServer.TextureRdCreate(output));
        Width = width;
        Height = height;
    }
    public void ShowNothing()
    {
        if (Width == 0) return;
        TextureManager.Replace(this, CreateBlack());
        Width = Height = 0;
    }

    public virtual void Free() => RenderingServer.FreeRid(Rid);
}

/// <summary>
/// Shows the pictures of a VideoPlayer
/// </summary>
public class VideoTexture : StreamedTexture
{
    private static Rid _shader;
    private static Rid _pipeline;
    private static Rid _sampler;

    private VideoFrames _frames;
    private readonly Rid[] _planes = new Rid[3];
    private Rid _output;
    private Rid _uniforms;
    private Parameters _parameters;

    /// <summary>
    /// Unity has two players for videos, and which one plays a video changes how it looks: its own treats all colors as BT.709 and
    /// doesn't turn pictures that say they're rotated, libVLC treats them as BT.601 and turns them. People place and size things in
    /// Resonite by how they look there, so this does the same
    /// </summary>
    public bool LikeUnityPlayer;

    [StructLayout(LayoutKind.Sequential)]
    private struct Parameters
    {
        public Vector2I Origin;
        public Vector2I StepX;
        public Vector2I StepY;
        public Vector2I Size;
        public Vector4 Color;
        public float Offset;
        public float Scale;
        public float LastU;
        public float Padding;
    }

    /// <summary>
    /// Size as the host should know it
    /// </summary>
    public static Vector2I GetSize(VideoPlayer player, bool likeUnityPlayer) =>
        likeUnityPlayer && player.Orientation >= Orientation.LeftTop ? new Vector2I(player.Height, player.Width) : new Vector2I(player.Width, player.Height);

    /// <summary>
    /// Uploads the newest picture if there is one. Returns whether the size changed
    /// </summary>
    public bool Update(VideoPlayer player)
    {
        var frames = player.Frames;
        if (frames is null || !frames.TryBeginRead(out var y, out var u, out var v)) return false;
        var sizeChanged = false;
        try
        {
            if (frames != _frames)
            {
                sizeChanged = Create(frames, LikeUnityPlayer ? player.Orientation : Orientation.TopLeft);
                _frames = frames;
            }
            var device = Device;
            device.TextureUpdate(_planes[0], 0, y);
            device.TextureUpdate(_planes[1], 0, u);
            device.TextureUpdate(_planes[2], 0, v);
        }
        finally
        {
            frames.EndRead();
        }
        Convert();
        Uploads++;
        return sizeChanged;
    }

    private bool Create(VideoFrames frames, Orientation orientation)
    {
        FreePlanes();
        _planes[0] = CreatePlane(frames.Pitch, frames.Height);
        _planes[1] = CreatePlane(frames.ChromaPitch, frames.ChromaHeight);
        _planes[2] = CreatePlane(frames.ChromaPitch, frames.ChromaHeight);

        int right = frames.Width - 1, bottom = frames.Height - 1;
        //where the first row (y) and column (x) of the stored picture are in the one from VLC
        var (origin, stepX, stepY) = orientation switch
        {
            Orientation.TopRight => (new Vector2I(right, 0), Vector2I.Left, Vector2I.Down),
            Orientation.BottomLeft => (new Vector2I(0, bottom), Vector2I.Right, Vector2I.Up),
            Orientation.BottomRight => (new Vector2I(right, bottom), Vector2I.Left, Vector2I.Up),
            Orientation.LeftTop => (new Vector2I(0, 0), Vector2I.Down, Vector2I.Right),
            Orientation.LeftBottom => (new Vector2I(0, bottom), Vector2I.Up, Vector2I.Right),
            Orientation.RightTop => (new Vector2I(right, 0), Vector2I.Down, Vector2I.Left),
            Orientation.RightBottom => (new Vector2I(right, bottom), Vector2I.Up, Vector2I.Left),
            _ => (Vector2I.Zero, Vector2I.Right, Vector2I.Down),
        };
        var size = orientation >= Orientation.LeftTop ? new Vector2I(frames.Height, frames.Width) : new Vector2I(frames.Width, frames.Height);
        var sizeChanged = size.X != Width || size.Y != Height;
        var output = CreateOutput(size.X, size.Y);
        Show(output, size.X, size.Y);
        if (_output.IsValid) Device.FreeRid(_output);
        _output = output;

        var (red, blue) = LikeUnityPlayer ? (0.2126f, 0.0722f) : (0.299f, 0.114f); //BT.709 or BT.601
        var green = 1 - red - blue;
        var range = frames.FullRange ? 1 : 255f / 224;
        _parameters = new Parameters
        {
            Origin = origin, StepX = stepX, StepY = stepY, Size = size,
            Color = new Vector4(2 * (1 - red), 2 * (1 - blue) * blue / green, 2 * (1 - red) * red / green, 2 * (1 - blue)) * range,
            Offset = frames.FullRange ? 0 : 16f / 255,
            Scale = frames.FullRange ? 1 : 255f / 219,
            LastU = ((frames.Width + 1) / 2 - 0.5f) / frames.ChromaPitch,
        };

        CreatePipeline();
        var uniforms = new Array<RDUniform>();
        for (var i = 0; i < 3; i++)
        {
            var uniform = new RDUniform { UniformType = RenderingDevice.UniformType.SamplerWithTexture, Binding = i };
            uniform.AddId(_sampler);
            uniform.AddId(_planes[i]);
            uniforms.Add(uniform);
        }
        var image = new RDUniform { UniformType = RenderingDevice.UniformType.Image, Binding = 3 };
        image.AddId(output);
        uniforms.Add(image);
        _uniforms = Device.CreateUniformSet(uniforms, _shader, 0);
        return sizeChanged;
    }
    private static Rid CreatePlane(int width, int height) => Device.CreateTexture(new RDTextureFormat
    {
        Width = (uint)width,
        Height = (uint)height,
        Format = RenderingDevice.DataFormat.R8Unorm,
        UsageBits = RenderingDevice.TextureUsageBits.SamplingBit | RenderingDevice.TextureUsageBits.CanUpdateBit,
    });
    private static void CreatePipeline()
    {
        if (_pipeline.IsValid) return;
        var file = GD.Load<RDShaderFile>("res://Resources/Compute/VideoToRgb.glsl");
        _shader = SafeCalls.Call(file.GetSpirV(), i => Device.ShaderCreateFromSpirV(i));
        _pipeline = Device.CreateComputePipeline(_shader);
        _sampler = SafeCalls.Call(new RDSamplerState { MinFilter = RenderingDevice.SamplerFilter.Linear, MagFilter = RenderingDevice.SamplerFilter.Linear }, i => Device.SamplerCreate(i));
    }

    private void Convert()
    {
        var device = Device;
        var list = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(list, _pipeline);
        device.ComputeListBindUniformSet(list, _uniforms, 0);
        var data = MemoryMarshal.AsBytes(new ReadOnlySpan<Parameters>(in _parameters));
        device.ComputeListSetPushConstant(list, data, (uint)data.Length);
        device.ComputeListDispatch(list, (uint)(Width + 7) / 8, (uint)(Height + 7) / 8, 1);
        device.ComputeListEnd();
    }

    private void FreePlanes()
    {
        for (var i = 0; i < _planes.Length; i++)
        {
            if (_planes[i].IsValid) Device.FreeRid(_planes[i]); //the uniform set goes with them
            _planes[i] = new Rid();
        }
    }
    public override void Free()
    {
        FreePlanes();
        base.Free();
        if (_output.IsValid) Device.FreeRid(_output);
    }
}
