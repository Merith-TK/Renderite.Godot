using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;
using Environment = Godot.Environment;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// A mirror, or a window to another place: a render texture with what a viewer would see through a renderer. Unity draws it again for
/// each camera that sees the renderer. Here only the main camera counts, other cameras see its picture
/// </summary>
//TODO: other cameras, and both eyes in VR. each needs a View of its own. unity puts the eyes side by side in the same texture
public class CameraPortalInstance : SceneInstance
{
    private CameraPortalState _state;
    private MeshInstance _mesh;
    private RenderTextureEntry _texture;
    private readonly View _view = new();
    public ILodCamera LodCamera => _view;

    /// <param name="state">New settings from the host</param>
    /// <param name="mesh">The renderer with the picture, can be null</param>
    public void UpdateState(CameraPortalState state, MeshInstance mesh)
    {
        _state = state;
        _mesh = mesh;
        var texture = state.renderTextureId < 0 ? null : RendererManager.Instance.AssetManager.TextureManager.GetRenderTexture(state.renderTextureId);
        if (texture == _texture) return;
        _view.Detach();
        _texture = texture;
    }

    /// <summary>
    /// Places the camera for this frame. Called every frame, after the main camera has been updated
    /// </summary>
    public void Update(Camera3D viewer, global::Godot.Collections.Array<Plane> frustum)
    {
        if (_texture is null || _mesh is not { Initialized: true, InstanceValid: true } || !Base.IsVisibleInTree() || !_mesh.Base.IsVisibleInTree()
            || (_mesh.Base.LayerMask & viewer.CullMask) == 0 || !IsInside(frustum, _mesh.Base.GlobalTransform * _mesh.Mesh.Bounds))
        {
            _view.Hide(_texture);
            return;
        }

        var from = viewer.GlobalTransform.Orthonormalized();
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
        if (!transform.IsFinite() || !normal.IsFinite() || normal.IsZeroApprox() || scale < 1e-6f)
        {
            _view.Hide(_texture);
            return;
        }
        normal = normal.Normalized();
        _view.Show(_texture, transform, scale, new Plane(normal, position + normal * _state.planeOffset), viewer, _state);
    }

    private static Transform3D Reflection(Vector3 normal, Vector3 position)
    {
        Vector3 Reflect(Vector3 v) => v - 2f * normal.Dot(v) * normal;
        return new Transform3D(new Basis(Reflect(Vector3.Right), Reflect(Vector3.Up), Reflect(Vector3.Back)), 2f * normal.Dot(position) * normal);
    }

    private static bool IsInside(global::Godot.Collections.Array<Plane> frustum, Aabb bounds)
    {
        foreach (var plane in frustum) //they face outwards
            if (plane.DistanceTo(bounds.GetSupport(-plane.Normal)) > 0f) return false;
        return true;
    }

    //it has nothing to show or hide itself
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        _view.Free();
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
        LodView? ILodCamera.LodView => _lodView;
        private uint _lodMask;
        uint ILodCamera.LodMask
        {
            get => _lodMask;
            set
            {
                _lodMask = value;
                RenderingServer.CameraSetCullMask(_camera, TransformNode.DefaultMask | value);
            }
        }

        public void Show(RenderTextureEntry texture, Transform3D transform, float scale, Plane clip, Camera3D viewer, CameraPortalState state)
        {
            //godot has no shadows from directional lights if the transform is mirrored. so it's the picture that is, see TextureFlags.FlipU
            var mirrored = transform.Basis.Determinant() < 0f;
            if (mirrored) transform *= Transform3D.FlipX;
            transform = transform.Orthonormalized();

            //overrideFarClip only changes the distance of shadows in unity
            var near = viewer.Near / scale;
            var far = Mathf.Max(viewer.Far / scale, near + 1e-3f);
            var size = viewer.GetViewport().GetVisibleRect().Size;
            var projection = Projection.CreatePerspective(viewer.Fov, size.X / Mathf.Max(size.Y, 1f), near, far, false);
            if (clip.DistanceTo(transform.Origin) < 0f) projection = ClipNear(projection, transform, clip);
            RenderingServer.CameraSetTransform(_camera, transform);
            RenderingServer.CameraSetXRProjections(_camera, [projection], [Transform3D.Identity]);
            RenderingServer.CameraSetCullMask(_camera, TransformNode.DefaultMask | _lodMask);
            _lodView = new LodView(transform.Origin, Mathf.Tan(Mathf.DegToRad(viewer.Fov) * 0.5f), false, TransformNode.DefaultMask);

            var clearMode = state.overrideClearFlag ?? CameraClearMode.Skybox;
            var transparent = clearMode is not CameraClearMode.Skybox;
            var shadows = !state.disableShadows;
            texture.SetFlipU(mirrored);
            if (texture == _texture && _attached == (shadows, transparent))
            {
                texture.SetEnabled(_camera, true);
                return;
            }
            _texture = texture;
            _attached = (shadows, transparent);
            _environment ??= transparent ? CameraInstance.CreateEnvironment() : null;
            RenderingServer.CameraSetEnvironment(_camera, transparent ? _environment.GetRid() : new Rid());
            texture.Attach(_camera, true, transparent);
            texture.SetShadows(shadows);
        }

        public void Hide(RenderTextureEntry texture)
        {
            _lodView = null;
            texture?.SetEnabled(_camera, false);
        }

        public void Detach()
        {
            _lodView = null;
            _texture?.Detach(_camera);
            _texture = null;
        }

        public void Free()
        {
            Detach();
            LodCameras.Release(this);
            RenderingServer.FreeRid(_camera);
            _environment = null;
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
    public static void UpdateAll(ICollection<RenderSpace> spaces, Camera3D viewer)
    {
        global::Godot.Collections.Array<Plane> frustum = null;
        foreach (var space in spaces)
            foreach (var portal in space.CameraPortals) portal.Update(viewer, frustum ??= viewer.GetFrustum());
    }
}
