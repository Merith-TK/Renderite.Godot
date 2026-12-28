using System.Collections.Generic;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Moves a node, but only for some cameras. For example the user's own head, which others see a bit later than the user
/// </summary>
public class TransformOverrideInstance : SceneInstance
{
    private RenderTransformOverrideState? _state;
    /// <summary>
    /// Skinned meshes ignore all others, like in unity
    /// </summary>
    private readonly List<SkinnedMeshInstance> _meshes = [];

    public RenderingContext Context => _state?.context ?? default;

    /// <param name="meshes">Null if they didn't change, can contain null</param>
    public void UpdateState(RenderTransformOverrideState state, IEnumerable<SkinnedMeshInstance> meshes)
    {
        _state = state;
        if (meshes is not null)
        {
            Unregister();
            foreach (var mesh in meshes)
            {
                if (mesh is null || _meshes.Contains(mesh)) continue;
                _meshes.Add(mesh);
                mesh.TransformOverrides.Add(this);
            }
        }
        foreach (var mesh in _meshes) ViewOverrides.Invalidate(mesh);
        Base.SetOverride(this, true);
    }

    public RenderTransform Apply(RenderTransform pose)
    {
        if (_state is not { } state) return pose;
        return new RenderTransform(state.PositionOverride ?? pose.position, state.RotationOverride ?? pose.rotation, state.ScaleOverride ?? pose.scale);
    }

    private void Unregister()
    {
        foreach (var mesh in _meshes)
        {
            mesh.TransformOverrides.Remove(this);
            ViewOverrides.Invalidate(mesh);
        }
        _meshes.Clear();
    }

    //it has nothing to show or move itself
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        Unregister();
        if (GodotObject.IsInstanceValid(Base)) Base.SetOverride(this, false);
        _state = null;
        base.Cleanup();
    }
}
