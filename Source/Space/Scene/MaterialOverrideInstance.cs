using System.Collections.Generic;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Gives a renderer other materials, but only for some cameras
/// </summary>
public class MaterialOverrideInstance : SceneInstance
{
    private MeshInstance _mesh;
    private MaterialOverrideState[] _materials = [];

    public RenderingContext Context { get; private set; }

    /// <param name="mesh">Can be null</param>
    public void UpdateState(RenderingContext context, MeshInstance mesh, MaterialOverrideState[] materials)
    {
        if (_mesh != mesh) Unregister();
        Context = context;
        _materials = materials;
        _mesh = mesh;
        if (mesh is null) return;
        if (!mesh.MaterialOverrides.Contains(this)) mesh.MaterialOverrides.Add(this);
        ViewOverrides.Invalidate(mesh);
    }

    public void Apply(MaterialInstance[] materials)
    {
        foreach (var item in _materials)
            if (item.materialSlotIndex >= 0 && item.materialSlotIndex < materials.Length)
                materials[item.materialSlotIndex] = RendererManager.Instance.AssetManager.MaterialManager.Materials.GetValueOrDefault(item.materialAssetId);
    }

    private void Unregister()
    {
        if (_mesh is null) return;
        _mesh.MaterialOverrides.Remove(this);
        ViewOverrides.Invalidate(_mesh);
        _mesh = null;
    }

    //it has nothing to show or move itself
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        Unregister();
        base.Cleanup();
    }
}
