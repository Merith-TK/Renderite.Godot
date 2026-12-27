using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;
using Environment = Godot.Environment;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// A camera that draws to a render texture. The main camera is in HeadOutputManager
/// </summary>
//TODO: excluded objects without a selective render list, several cameras for one texture, viewport rects, shadows, post processing
public class CameraInstance : SceneInstance
{
    //layer mask bits of selective cameras, see TransformNode.LayerMask
    private const uint SelectiveMasks = ~(TransformNode.DefaultMask | TransformNode.OverlayMask);
    private static uint _usedMasks;

    private Rid _camera;
    private RenderTextureEntry _texture;
    private CameraState _state;
    private uint _mask;
    private TransformNode[] _selective = [];
    private TransformNode[] _excluded = [];
    private Environment _environment;

    protected override void OnInitialize() => _camera = RenderingServer.CameraCreate();

    public void UpdateState(CameraState state, TransformNode[] selective, TransformNode[] excluded)
    {
        _state = state;
        SetSelective(selective, excluded);
        RenderingServer.CameraSetCullMask(_camera, _mask != 0 ? _mask : TransformNode.DefaultMask);

        var texture = state.renderTextureAssetId < 0 ? null : RendererManager.Instance.AssetManager.TextureManager.GetRenderTexture(state.renderTextureAssetId);
        if (texture != _texture)
        {
            _texture?.Detach(_camera);
            _texture = texture;
        }
        UpdateBackground();
        InstanceValid = true;
        UpdateTransform();
        _texture?.Attach(_camera, state.enabled, state.clearMode is not CameraClearMode.Skybox && !HasOpaqueBackground);
    }

    private bool HasOpaqueBackground => _state.clearMode is CameraClearMode.Color && _state.backgroundColor.w >= 1f;
    private void UpdateBackground()
    {
        if (_state.clearMode is CameraClearMode.Skybox)
        {
            RenderingServer.CameraSetEnvironment(_camera, new Rid());
            return;
        }
        if (_environment is null)
        {
            //the light still comes from the sky, like in unity
            var sky = Main.Instance.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment?.Sky;
            _environment = new Environment { Sky = sky, AmbientLightSource = Environment.AmbientSource.Sky, ReflectedLightSource = Environment.ReflectionSource.Sky };
        }
        _environment.BackgroundMode = HasOpaqueBackground ? Environment.BGMode.Color : Environment.BGMode.ClearColor;
        _environment.BackgroundColor = _state.backgroundColor.ToGodotColor();
        RenderingServer.CameraSetEnvironment(_camera, _environment.GetRid());
    }

    private void SetSelective(TransformNode[] selective, TransformNode[] excluded)
    {
        if (selective.Length == 0) excluded = [];
        if (selective.SequenceEqual(_selective) && excluded.SequenceEqual(_excluded)) return;
        foreach (var node in _selective.Concat(_excluded))
            if (GodotObject.IsInstanceValid(node)) node.SetCameraMask(_mask, null);
        _selective = selective;
        _excluded = excluded;

        if (selective.Length == 0) FreeMask();
        else if (_mask == 0)
        {
            var free = SelectiveMasks & ~_usedMasks;
            _mask = free & (~free + 1); //lowest bit
            _usedMasks |= _mask;
            if (_mask == 0) GD.PushWarning("Too many cameras that only draw some objects, this one draws everything");
        }
        if (_mask == 0) return;
        foreach (var node in selective) node?.SetCameraMask(_mask, true);
        foreach (var node in excluded) node?.SetCameraMask(_mask, false);
    }
    private void FreeMask()
    {
        _usedMasks &= ~_mask;
        _mask = 0;
    }

    protected override void UpdateTransform()
    {
        var transform = Base.GlobalTransform;
        var scale = _state.useTransformScale ? transform.Basis.Scale.Abs().Dot(Vector3.One) / 3f : 1f;
        scale = float.IsNaN(scale) ? 1e-5f : Mathf.Clamp(scale, 1e-5f, 1e6f);
        var near = Mathf.Clamp(_state.nearClip * scale, 1e-4f, 1e6f);
        var far = Mathf.Clamp(_state.farClip * scale, near + 1e-4f, 1e6f);
        //TODO: panoramic
        if (_state.projection is CameraProjection.Orthographic)
            RenderingServer.CameraSetOrthogonal(_camera, Mathf.Clamp(_state.orthographicSize * scale, 1e-6f, 1e6f) * 2f, near, far);
        else RenderingServer.CameraSetPerspective(_camera, Mathf.Clamp(_state.fieldOfView, 1f, 179f), near, far);

        //unity's cameras look along +Z
        if (transform.Basis.Determinant() == 0) return;
        RenderingServer.CameraSetTransform(_camera, transform.Orthonormalized() * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero));
    }

    //it has nothing to show or hide itself
    protected override void OnVisibilityChanged() { }

    public override void Cleanup()
    {
        _texture?.Detach(_camera);
        _texture = null;
        SetSelective([], []);
        base.Cleanup();
        RenderingServer.FreeRid(_camera);
        _environment = null;
    }
}
