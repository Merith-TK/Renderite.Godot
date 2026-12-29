using System;
using Godot;
using Godot.Collections;
using Array = Godot.Collections.Array;

namespace Renderite.Godot.Source.Helpers;

/// <summary>
/// Godot's C# functions only keep the object they're called on alive, not what's given to them, and make a temporary array if an optional
/// one is left out. If the garbage collector runs during the call, godot uses freed memory and crashes (seen in MeshAddSurfaceFromArrays,
/// in worlds with many meshes). So use these for everything that gets an array, a dictionary, or an object that isn't stored anywhere.
/// The same is true for names: store them in a static StringName instead of writing them in the call
/// </summary>
public static class SafeCalls
{
    private static readonly Array NoBlendShapes = [];
    private static readonly Dictionary NoLods = [];
    private static readonly Array<Transform3D> NoOffsets = [];
    private static readonly Array<byte[]> NoData = [];
    private static readonly Array<RDPipelineSpecializationConstant> NoConstants = [];

    public static void AddSurface(Rid mesh, RenderingServer.PrimitiveType primitive, Array arrays, RenderingServer.ArrayFormat format = RenderingServer.ArrayFormat.FlagFormatVersion1)
    {
        RenderingServer.MeshAddSurfaceFromArrays(mesh, primitive, arrays, NoBlendShapes, NoLods, format);
        GC.KeepAlive(arrays);
    }
    public static void AddSurface(Rid mesh, Dictionary surface)
    {
        RenderingServer.MeshAddSurface(mesh, surface);
        GC.KeepAlive(surface);
    }

    public static Rid CreateTexture(Image image) => Call(image, RenderingServer.Texture2DCreate);
    public static Rid CreateCubemap(Array<Image> faces) => Call(faces, i => RenderingServer.Texture2DLayeredCreate(i, RenderingServer.TextureLayeredType.Cubemap));
    public static Rid CreateTexture3D(Image.Format format, int width, int height, Array<Image> slices) =>
        Call(slices, i => RenderingServer.Texture3DCreate(format, width, height, i.Count, false, i));

    public static void SetXRProjections(Rid camera, Array<Projection> projections, Array<Transform3D> offsets = null)
    {
        offsets ??= NoOffsets;
        RenderingServer.CameraSetXRProjections(camera, projections, offsets);
        GC.KeepAlive(projections);
        GC.KeepAlive(offsets);
    }

    public static Rid CreateUniformSet(this RenderingDevice device, Array<RDUniform> uniforms, Rid shader, uint set) =>
        Call(uniforms, i => device.UniformSetCreate(i, shader, set));
    public static Rid CreateTexture(this RenderingDevice device, RDTextureFormat format, Array<byte[]> data = null)
    {
        var view = new RDTextureView();
        data ??= NoData;
        var result = device.TextureCreate(format, view, data);
        GC.KeepAlive(format);
        GC.KeepAlive(view);
        GC.KeepAlive(data);
        return result;
    }
    public static Rid CreateComputePipeline(this RenderingDevice device, Rid shader) => device.ComputePipelineCreate(shader, NoConstants);
    public static Rid CreateRenderPipeline(this RenderingDevice device, Rid shader, long framebufferFormat, RDPipelineMultisampleState samples,
        RDPipelineDepthStencilState depth, RDPipelineColorBlendState blend)
    {
        var rasterization = new RDPipelineRasterizationState();
        var result = device.RenderPipelineCreate(shader, framebufferFormat, -1, RenderingDevice.RenderPrimitive.Triangles, rasterization, samples, depth, blend, 0, 0, NoConstants);
        GC.KeepAlive(rasterization);
        GC.KeepAlive(samples);
        GC.KeepAlive(depth);
        GC.KeepAlive(blend);
        return result;
    }

    /// <summary>
    /// For anything else that gets one object
    /// </summary>
    public static TResult Call<T, TResult>(T argument, Func<T, TResult> call) where T : class
    {
        var result = call(argument);
        GC.KeepAlive(argument);
        return result;
    }
}
