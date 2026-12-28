using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;
using Environment = Godot.Environment;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// A mirror, or a window to another place: a render texture with what a viewer would see through a renderer. Unity draws it again for
/// each camera that sees the renderer. Here only the main camera counts, other cameras see its picture. In VR there's a texture for each
/// eye, unity puts them side by side in the same one
/// </summary>
//TODO: other cameras. each needs a View of its own
public class CameraPortalInstance : SceneInstance
{
    private CameraPortalState _state;
    private MeshInstance _mesh;
    private RenderTextureEntry _texture;
    //for each eye, the first one is also the desktop's
    private readonly View[] _views = [new(), new()];
    public IEnumerable<ILodCamera> Views => _views;

    /// <param name="state">New settings from the host</param>
    /// <param name="mesh">The renderer with the picture, can be null</param>
    public void UpdateState(CameraPortalState state, MeshInstance mesh)
    {
        _state = state;
        _mesh = mesh;
        var texture = state.renderTextureId < 0 ? null : RendererManager.Instance.AssetManager.TextureManager.GetRenderTexture(state.renderTextureId);
        if (texture == _texture) return;
        foreach (var view in _views) view.Detach();
        _texture = texture;
    }

    /// <summary>
    /// Places the camera for this frame. Called every frame, after the main camera has been updated
    /// </summary>
    public void Update(Camera3D viewer, (Transform3D transform, Projection projection)[] eyes)
    {
        if (_texture is null || _mesh is not { Initialized: true, InstanceValid: true } || !Base.IsVisibleInTree() || !_mesh.Base.IsVisibleInTree()
            || (_mesh.Base.FullLayerMask & viewer.CullMask) == 0)
        {
            Hide(0);
            return;
        }

        var bounds = _mesh.Base.GlobalTransform * _mesh.Mesh.Bounds;
        var stereo = eyes.Length > 1;
        if (stereo) _texture.GetRightEye();
        _texture.SetStereo(stereo);
        for (var i = 0; i < _views.Length; i++)
        {
            if (i >= eyes.Length || !IsInside(eyes[i].transform, eyes[i].projection, bounds) || !Show(i, eyes[i].transform, eyes[i].projection, viewer)) Hide(i, i + 1);
        }
    }
    private RenderTextureEntry GetTexture(int eye) => eye == 0 ? _texture : _texture?.RightEye;
    private void Hide(int first, int end = 2)
    {
        for (var i = first; i < end; i++) _views[i].Hide(GetTexture(i));
    }

    private bool Show(int eye, Transform3D from, Projection projection, Camera3D viewer)
    {
        var node = _mesh.Base.GlobalTransform;
        Transform3D transform;
        Vector3 position, normal;
        if (_state.portalMode)
        {
            transform = _state.portalTransform.ToGodot().AffineInverse() * from;
            position = _state.portalPlanePosition.ToGodot();
            normal = -_state.portalPlaneNormal.ToGodot();
        }
        else
        {
            normal = node.Basis.Orthonormalized() * _state.planeNormal.ToGodot();
            position = node.Origin;
            transform = Reflection(normal.Normalized(), position + normal.Normalized() * _state.planeOffset) * from;
        }
        var scale = Mathf.Pow(Mathf.Abs(transform.Basis.Determinant()), 1f / 3f);
        if (!transform.IsFinite() || !normal.IsFinite() || normal.IsZeroApprox() || scale < 1e-6f) return false;
        normal = normal.Normalized();
        _views[eye].Show(GetTexture(eye), transform, scale, new Plane(normal, position + normal * _state.planeOffset), projection, viewer, _state);
        //both eyes use the material's flags of the left one
        if (eye == 0) _texture.SetFlipU(transform.Basis.Determinant() < 0f);
        return true;
    }

    private static Transform3D Reflection(Vector3 normal, Vector3 position)
    {
        Vector3 Reflect(Vector3 v) => v - 2f * normal.Dot(v) * normal;
        return new Transform3D(new Basis(Reflect(Vector3.Right), Reflect(Vector3.Up), Reflect(Vector3.Back)), 2f * normal.Dot(position) * normal);
    }

    /// <summary>
    /// Whether an eye could see it: not all corners are on the outside of the same side of the view
    /// </summary>
    private static bool IsInside(Transform3D eye, Projection projection, Aabb bounds)
    {
        var toEye = eye.AffineInverse();
        var outside = 0b111111;
        for (var i = 0; i < 8; i++)
        {
            var corner = toEye * bounds.GetEndpoint(i);
            var clip = projection * new Vector4(corner.X, corner.Y, corner.Z, 1f);
            for (var axis = 0; axis < 3; axis++)
            {
                if (clip[axis] <= clip.W) outside &= ~(1 << axis);
                if (clip[axis] >= -clip.W) outside &= ~(8 << axis);
            }
        }
        return outside == 0;
    }

    //it has nothing to show or hide itself
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        foreach (var view in _views) view.Free();
        _texture = null;
        _mesh = null;
        base.Cleanup();
    }

    /// <summary>
    /// The camera for one viewer
    /// </summary>
    private class View : ILodCamera
    {
        private readonly Rid _camera = RenderingServer.CameraCreate();
        private RenderTextureEntry _texture;
        private Environment _environment;
        private (bool shadows, bool transparent) _attached;
        private LodView? _lodView;
        LodView? ILodCamera.LodView => _lodView is { } view ? view with { CullMask = ViewContexts.GetCullMask(_camera) } : null;
        private uint _lodMask;
        uint ILodCamera.LodMask
        {
            get => _lodMask;
            set => ViewContexts.SetLodMask(_camera, _lodMask = value);
        }

        public void Show(RenderTextureEntry texture, Transform3D transform, float scale, Plane clip, Projection eye, Camera3D viewer, CameraPortalState state)
        {
            //godot has no shadows from directional lights if the transform is mirrored. so it's the picture that is, see TextureFlags.FlipU
            var mirrored = transform.Basis.Determinant() < 0f;
            if (mirrored) transform *= Transform3D.FlipX;
            transform = transform.Orthonormalized();

            //overrideFarClip only changes the distance of shadows in unity
            var near = viewer.Near / scale;
            var far = Mathf.Max(viewer.Far / scale, near + 1e-3f);
            var projection = SetClipPlanes(eye, near, far);
            //lenses are off center. mirrors draw the picture the other way around
            if (mirrored) projection.Z.X = -projection.Z.X;
            var halfHeight = 1f / projection.Y.Y;
            if (clip.DistanceTo(transform.Origin) < 0f) projection = ClipNear(projection, transform, clip);
            RenderingServer.CameraSetTransform(_camera, transform);
            RenderingServer.CameraSetXRProjections(_camera, [projection], [Transform3D.Identity]);
            ViewContexts.Set(_camera, state.portalMode ? RenderingContext.Portal : RenderingContext.Mirror, TransformNode.DefaultMask, true);
            _lodView = new LodView(transform.Origin, halfHeight, false, 0);

            var clearMode = state.overrideClearFlag ?? CameraClearMode.Skybox;
            var transparent = clearMode is not CameraClearMode.Skybox;
            var shadows = !state.disableShadows;
            if (texture == _texture && _attached == (shadows, transparent))
            {
                texture.SetEnabled(_camera, true);
                return;
            }
            _texture = texture;
            _attached = (shadows, transparent);
            _environment ??= transparent ? CameraInstance.CreateEnvironment() : null;
            RenderingServer.CameraSetEnvironment(_camera, transparent ? _environment.GetRid() : new Rid());
            texture.Attach(_camera, true, new CameraTarget(transparent, CameraTarget.All, Shadows: shadows));
        }

        public void Hide(RenderTextureEntry texture)
        {
            _lodView = null;
            texture?.SetEnabled(_camera, false);
            if (_texture is not null) ViewContexts.Set(_camera, RenderingContext.Mirror, TransformNode.DefaultMask, false);
        }

        public void Detach()
        {
            _lodView = null;
            _texture?.Detach(_camera);
            _texture = null;
            ViewContexts.Remove(_camera);
        }

        public void Free()
        {
            Detach();
            LodCameras.Release(this);
            RenderingServer.FreeRid(_camera);
            _environment = null;
        }

        private static Projection SetClipPlanes(Projection projection, float near, float far)
        {
            projection.Z.Z = -(far + near) / (far - near);
            projection.W.Z = -2f * far * near / (far - near);
            return projection;
        }

        /// <summary>
        /// Moves the near plane of a projection onto any other plane, so nothing behind a mirror is in front of it.
        /// See "Oblique View Frustum Depth Projection and Clipping" by Eric Lengyel
        /// </summary>
        //TODO: godot gets the distance for shadows of directional lights from the far plane, which this tilts. they are missing
        private static Projection ClipNear(Projection projection, Transform3D camera, Plane plane)
        {
            var normal = camera.Basis.Inverse() * plane.Normal;
            var clip = new Vector4(normal.X, normal.Y, normal.Z, plane.DistanceTo(camera.Origin));
            //godot divides by this for shadows of directional lights. it's 0 for a mirror on the floor when looking straight ahead, which gave
            //errors every frame and made it 30 times slower. this moves the plane by 1 cm at 100 m
            if (Mathf.Abs(clip.Z) < 1e-4f) clip.Z = clip.Z > 0f ? 1e-4f : -1e-4f;
            //the corner of the view that is farthest from it
            var corner = projection.Inverse() * new Vector4(Mathf.Sign(clip.X), Mathf.Sign(clip.Y), 1f, 1f);
            clip *= 2f / clip.Dot(corner);
            projection.X.Z = clip.X - projection.X.W;
            projection.Y.Z = clip.Y - projection.Y.W;
            projection.Z.Z = clip.Z - projection.Z.W;
            projection.W.Z = clip.W - projection.W.W;
            return projection;
        }
    }

    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void UpdateAll(ICollection<RenderSpace> spaces, HeadOutputManager output)
    {
        (Transform3D, Projection)[] eyes = null;
        var viewer = output.ActiveCamera;
        foreach (var space in spaces)
            foreach (var portal in space.CameraPortals) portal.Update(viewer, eyes ??= output.GetEyes());
    }
}
