using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Shows one of several sets of renderers, depending on how large the group is on the screen. Godot's visibility ranges
/// depend on each renderer's own position and not on the field of view, so this chooses the levels itself, for every camera.
/// Unity never fades between levels either: resonite's unity renderer ignores the settings for it
/// </summary>
public class LodGroupInstance : SceneInstance
{
    //unity ignores the rest
    private const int MaxLevels = 8;

    private float[] _heights = [];
    /// <summary>
    /// With a bit for each level a renderer is in
    /// </summary>
    private readonly List<(MeshInstance renderer, uint levels)> _renderers = [];
    //unity only calculates these when the group changes, even if renderers move or their meshes change later
    private Vector3 _center;
    private float _size = 1f;

    private bool _moved = true;
    private Vector3 _globalCenter;
    private float _globalSize;
    /// <summary>
    /// The level each camera sees, 4 bits each
    /// </summary>
    private ulong _levels = ulong.MaxValue;
    private bool _changed;

    /// <param name="levels">All levels of the group</param>
    /// <param name="renderers">The renderers of each level, one after another, can contain null</param>
    public void UpdateState(ReadOnlySpan<LODState> levels, ReadOnlySpan<MeshInstance> renderers)
    {
        if (levels.Length > MaxLevels) levels = levels[..MaxLevels];
        if (IsValid(levels))
        {
            var used = new Dictionary<MeshInstance, uint>();
            var next = 0;
            for (var i = 0; i < levels.Length; i++)
                foreach (var renderer in renderers.Slice(next, levels[i].rendererCount))
                {
                    next++;
                    //in unity a renderer only listens to the first group it's in
                    if (renderer is null || renderer.LodGroup is not null && renderer.LodGroup != this) continue;
                    used[renderer] = used.GetValueOrDefault(renderer) | 1u << i;
                }
            foreach (var (renderer, _) in _renderers)
                if (!used.ContainsKey(renderer)) Release(renderer);
            _renderers.Clear();
            foreach (var (renderer, bits) in used)
            {
                renderer.LodGroup = this;
                _renderers.Add((renderer, bits));
            }
            _heights = levels.ToArray().Select(i => Mathf.Clamp(i.screenRelativeTransitionHeight, 0f, 1f)).ToArray();
        }
        UpdateBounds();
        _moved = true;
        _changed = true;
    }

    /// <summary>
    /// Each level has to be smaller than the one before. Otherwise unity keeps the previous levels
    /// </summary>
    private static bool IsValid(ReadOnlySpan<LODState> levels)
    {
        for (var i = 1; i < levels.Length; i++)
            if (levels[i].screenRelativeTransitionHeight >= levels[i - 1].screenRelativeTransitionHeight) return false;
        return true;
    }

    private void UpdateBounds()
    {
        _center = Vector3.Zero;
        _size = 1f;
        var transform = Base.GlobalTransform;
        if (transform.Basis.Determinant() == 0f)
        {
            _size = 0f;
            return;
        }
        var toLocal = transform.AffineInverse();
        Aabb? bounds = null;
        foreach (var (renderer, _) in _renderers)
        {
            if (renderer.LocalBounds is not var (node, box)) continue;
            box = toLocal * node.GlobalTransform * box;
            bounds = bounds?.Merge(box) ?? box;
        }
        if (bounds is not { } all) return;
        _center = all.GetCenter();
        _size = all.GetLongestAxisSize();
    }

    /// <summary>
    /// Call this for renderers that are removed
    /// </summary>
    public void Forget(MeshInstance renderer)
    {
        _renderers.RemoveAll(i => i.renderer == renderer);
        renderer.LodGroup = null;
    }
    private static void Release(MeshInstance renderer)
    {
        renderer.LodGroup = null;
        renderer.SetLodVisibility(LodCameras.All);
    }

    protected override void UpdateTransform() => _moved = true;
    //it has nothing to show or hide itself
    protected override void OnVisibilityChanged() { }

    public override void Cleanup()
    {
        foreach (var (renderer, _) in _renderers) Release(renderer);
        _renderers.Clear();
        base.Cleanup();
    }

    private void Update(float bias, bool camerasChanged)
    {
        if (_renderers.Count == 0) return;
        if (_moved)
        {
            _moved = false;
            var transform = Base.GlobalTransform;
            _globalCenter = transform * _center;
            _globalSize = _size * LossyScale(transform.Basis);
        }
        ulong levels = 0;
        for (var i = 0; i < LodCameras.Count; i++) levels |= (ulong)GetLevel(LodCameras.GetView(i), bias) << i * 4;
        if (levels == _levels && !_changed && !camerasChanged) return;
        _levels = levels;
        _changed = false;
        foreach (var (renderer, levelsOfRenderer) in _renderers)
        {
            uint visible = 0;
            for (var i = 0; i < LodCameras.Count; i++)
                if ((levelsOfRenderer >> (int)(levels >> i * 4 & 0xF) & 1) != 0) visible |= 1u << i;
            renderer.SetLodVisibility(visible, camerasChanged);
        }
    }

    private int GetLevel(LodView view, float bias)
    {
        var distance = view.Orthographic ? 1f : view.Position.DistanceTo(_globalCenter);
        var height = _globalSize * 0.5f / (distance * view.HalfHeight) * bias;
        for (var i = 0; i < _heights.Length; i++)
            if (height >= _heights[i]) return i;
        return MaxLevels;
    }

    /// <summary>
    /// The largest axis of unity's Transform.lossyScale
    /// </summary>
    private float LossyScale(Basis basis)
    {
        var (x, y, z) = (basis.X, basis.Y, basis.Z);
        var (xx, yy, zz) = (x.LengthSquared(), y.LengthSquared(), z.LengthSquared());
        const float skew = 1e-4f;
        if (Mathf.Abs(x.Dot(y)) <= skew * Mathf.Sqrt(xx * yy) && Mathf.Abs(x.Dot(z)) <= skew * Mathf.Sqrt(xx * zz) && Mathf.Abs(y.Dot(z)) <= skew * Mathf.Sqrt(yy * zz))
            return Mathf.Sqrt(Mathf.Max(xx, Mathf.Max(yy, zz)));
        //rotated in an unevenly scaled parent. unity takes the diagonal of what remains without the rotation
        var rotation = Basis.Identity;
        for (Node3D node = Base; node is not null; node = node.GetParent() as Node3D) rotation = node.Basis.Orthonormalized() * rotation;
        var scale = rotation.Transposed() * basis;
        return Mathf.Max(Mathf.Abs(scale.X.X), Mathf.Max(Mathf.Abs(scale.Y.Y), Mathf.Abs(scale.Z.Z)));
    }

    /// <summary>
    /// Chooses the levels for this frame. Call this after everything has its final transform
    /// </summary>
    public static void UpdateAll(ICollection<RenderSpace> spaces, HeadOutputManager output)
    {
        var any = false;
        foreach (var space in spaces) any |= space.IsActive && space.LodGroups.Count > 0;
        if (!any) return;
        var changed = LodCameras.Set(spaces.Where(i => i.IsActive).SelectMany(i => i.Cameras.Concat(i.CameraPortals.SelectMany(p => p.Views))).Prepend(output).Append(ProbeRenderer.LodCamera).Concat(Cameras.CameraTasks.LodCameras));
        //QualitySettings.lodBias in unity
        var bias = output.IsVRActive ? 3.8f : 2f;
        foreach (var space in spaces)
            if (space.IsActive || changed) //the masks of the old cameras must not stay anywhere
                foreach (var group in space.LodGroups) group.Update(bias, changed);
    }
}
