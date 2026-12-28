using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Shared;
using Environment = Godot.Environment;

namespace Renderite.Godot.Source;

/// <summary>
/// Renders what's around a reflection probe
/// </summary>
/// <param name="Target">Gets the cubemap to write to. Only called once the pictures are done</param>
/// <param name="Finished">Called when the target is done, or with null if it couldn't be rendered. Always called once</param>
/// <param name="Excluded">Everything on these nodes and their children is left out</param>
public record ProbeRenderJob(TransformNode Node, ReflectionProbeState State, int Size, bool Hdr, Func<ProbeCubemap> Target, Action<ProbeCubemap> Finished, TransformNode[] Excluded);

/// <summary>
/// Does one job at a time: six cameras draw in one frame, and the next frame makes a cubemap out of them. If the probe is time sliced by face, only one camera
/// draws per frame. Nothing here waits for the graphics card
/// </summary>
public static class ProbeRenderer
{
    private static readonly Queue<ProbeRenderJob> Jobs = new();
    private static ProbeRenderJob _current;
    private static int _facesDone;
    private static bool _sliced;
    private static ProbeCubemap _scratch;
    private static Rid[] _viewports;
    private static Rid[] _cameras;
    private static Environment _environment;

    /// <summary>
    /// All six cameras see the same LOD levels
    /// </summary>
    private class ProbeLodCamera : ILodCamera
    {
        public LodView? LodView => _current is not null && !_current.State.skyboxOnly && GodotObject.IsInstanceValid(_current.Node) && _current.Node.IsInsideTree()
            ? new LodView(_current.Node.GlobalPosition, 1f, false, ViewContexts.GetCullMask(_cameras[0])) : null;
        public uint LodMask
        {
            get;
            set
            {
                field = value;
                foreach (var camera in _cameras ?? []) ViewContexts.SetLodMask(camera, value);
            }
        }
    }
    private static readonly ProbeLodCamera LodCameraInstance = new();
    public static ILodCamera LodCamera => LodCameraInstance;

    //+X, -X, +Y, -Y, +Z, -Z in unity's space, with the up directions of its cubemaps
    private static readonly Basis[] Directions = new (Vector3 forward, Vector3 up)[]
    {
        (Vector3.Left, Vector3.Up), (Vector3.Right, Vector3.Up), (Vector3.Up, Vector3.Forward), (Vector3.Down, Vector3.Back), (Vector3.Back, Vector3.Up), (Vector3.Forward, Vector3.Up),
    }.Select(i => Basis.LookingAt(i.forward, i.up)).ToArray();

    /// <summary>
    /// Only for closing
    /// </summary>
    public static void Free()
    {
        _current = null;
        Jobs.Clear();
        foreach (var viewport in _viewports ?? []) RenderingServer.FreeRid(viewport);
        foreach (var camera in _cameras ?? [])
        {
            ViewContexts.Remove(camera);
            RenderingServer.FreeRid(camera);
        }
        _viewports = _cameras = null;
        _scratch?.Free();
        _scratch = null;
        _environment = null;
    }

    public static void Add(ProbeRenderJob job) => Jobs.Enqueue(job);

    private static bool IsPossible(ProbeRenderJob job) => GodotObject.IsInstanceValid(job.Node) && job.Node.IsInsideTree() && job.Node.IsVisibleInTree() && RenderingServer.GetRenderingDevice() is not null;

    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void Update()
    {
        if (_current is not null)
        {
            if (!IsPossible(_current)) Finish(null);
            else if (_facesDone < 6) RenderFaces();
            else Combine();
        }
        while (_current is null && Jobs.TryDequeue(out _current))
        {
            if (IsPossible(_current)) Start();
            else Finish(null);
        }
    }

    private static void Start()
    {
        if (_viewports is null)
        {
            _cameras = Enumerable.Range(0, 6).Select(_ => RenderingServer.CameraCreate()).ToArray();
            _viewports = _cameras.Select(camera =>
            {
                var viewport = RenderingServer.ViewportCreate();
                RenderingServer.ViewportSetUpdateMode(viewport, RenderingServer.ViewportUpdateMode.Disabled);
                RenderingServer.ViewportSetUseHdr2D(viewport, true); //linear
                RenderingServer.ViewportSetScenario(viewport, Main.Scenario);
                RenderingServer.ViewportSetParentViewport(viewport, Main.Instance.GetViewport().GetViewportRid());
                RenderingServer.ViewportAttachCamera(viewport, camera);
                RenderTextureEntry.SetShadows(viewport, true);
                RenderingServer.ViewportSetActive(viewport, true);
                return viewport;
            }).ToArray();
            _environment = CameraInstance.CreateEnvironment();
            _environment.BackgroundMode = Environment.BGMode.Color;
        }

        var state = _current.State;
        var isColor = state.clearFlags is ReflectionProbeClear.Color;
        if (isColor) _environment.BackgroundColor = state.backgroundColor.ToGodotColor();
        for (var i = 0; i < 6; i++)
        {
            RenderingServer.ViewportSetSize(_viewports[i], _current.Size, _current.Size);
            RenderingServer.CameraSetPerspective(_cameras[i], 90f, Mathf.Max(state.nearClip, 1e-3f), Mathf.Max(state.farClip, state.nearClip + 1e-3f));
            ViewContexts.Set(_cameras[i], null, CullMask, true);
            RenderingServer.CameraSetEnvironment(_cameras[i], isColor ? _environment.GetRid() : new Rid());
        }
        foreach (var node in _current.Excluded)
            if (GodotObject.IsInstanceValid(node)) node.IsExcluded = true;
        _facesDone = 0;
        _sliced = state.timeSlicingMode is ReflectionProbeTimeSlicingMode.IndividualFaces;
        RenderFaces();
    }

    private static uint CullMask => TransformNode.ProbeCameraMask | (_current.State.skyboxOnly ? 0 : TransformNode.DefaultMask);

    private static void RenderFaces()
    {
        for (var end = _sliced ? _facesDone + 1 : 6; _facesDone < end; _facesDone++)
        {
            RenderingServer.CameraSetTransform(_cameras[_facesDone], new Transform3D(Directions[_facesDone], _current.Node.GlobalPosition));
            RenderingServer.ViewportSetUpdateMode(_viewports[_facesDone], RenderingServer.ViewportUpdateMode.Once);
        }
    }

    private static void Combine()
    {
        var target = _current.Target();
        if (_scratch?.Size != _current.Size)
        {
            _scratch?.Free();
            _scratch = new ProbeCubemap(_current.Size);
        }
        CubemapProcessor.Combine(_viewports.Select(i => RenderingServer.TextureGetRdTexture(RenderingServer.ViewportGetTexture(i))).ToArray(), _scratch, target, _current.Hdr);
        Finish(target);
    }

    private static void Finish(ProbeCubemap result)
    {
        var job = _current;
        if (_cameras is not null)
            foreach (var camera in _cameras) ViewContexts.Set(camera, null, CullMask, false);
        _current = null;
        foreach (var node in job.Excluded)
            if (GodotObject.IsInstanceValid(node)) node.IsExcluded = false;
        job.Finished(result);
    }
}
