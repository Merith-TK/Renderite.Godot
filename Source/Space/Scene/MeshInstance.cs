using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Renderite.Godot.Source.Scene;

public class MeshInstance : AssetSceneInstance
{
    public MeshAsset Mesh
    {
        get;
        set
        {
            if (field == value) return;
            if (field is not null) field.MeshChanged -= OnMeshAssetChanged;
            field = value;
            if (InstanceRid == NullRid) return;
            InstanceValid = Mesh is not null;
            _currentBase = null; //force the base to be set again
            UpdateMaterials();
            if (field is not null) field.MeshChanged += OnMeshAssetChanged;
            OnMeshChanged();
        }
    }
    public MaterialInstance[] Materials = [];
    public int SortingOrder;

    private MaterialInstance[] _watchedMaterials = [];
    private Rid? _currentBase;

    /// <summary>
    /// The mesh variant the materials need (see MeshAsset.GetVariantMesh). There's only one mesh per instance, so if
    /// materials disagree the first one that needs a variant wins
    /// </summary>
    public MeshVariant MeshVariant =>
        Materials.Select(i => i?.MeshVariant ?? MeshVariant.Default).FirstOrDefault(i => i is not MeshVariant.Default);

    public void UpdateMaterials()
    {
        WatchMaterials();
        UpdateBase();
        if (!InstanceValid) return;
        var matCount = Mesh.SurfaceCount;
        for (var i = 0; i < matCount; i++)
        {
            var mat = Materials.ElementAtOrDefault(i);
            RenderingServer.InstanceSetSurfaceOverrideMaterial(InstanceRid, i, mat?.MaterialRid ?? new Rid());
        }
    }

    /// <summary>
    /// Switches between the regular mesh and its variants, depending on the materials
    /// </summary>
    private void UpdateBase()
    {
        if (InstanceRid == NullRid) return;
        var newBase = Mesh is null ? NullRid : Mesh.GetVariantMesh(MeshVariant);
        if (_currentBase == newBase) return;
        _currentBase = newBase;
        RenderingServer.InstanceSetBase(InstanceRid, newBase);
        OnBaseChanged();
    }

    /// <summary>
    /// Materials can change shader after they've been assigned, which can change whether the barycentric mesh is needed
    /// </summary>
    private void WatchMaterials()
    {
        foreach (var mat in _watchedMaterials)
            if (mat is not null) mat.ShaderChanged -= OnMaterialShaderChanged;
        _watchedMaterials = Materials.ToArray();
        foreach (var mat in _watchedMaterials)
            if (mat is not null) mat.ShaderChanged += OnMaterialShaderChanged;
    }
    private void OnMaterialShaderChanged(MaterialInstance obj) => UpdateMaterials();

    public RenderingServer.ShadowCastingSetting ShadowCasting
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RenderingServer.InstanceGeometrySetCastShadowsSetting(InstanceRid, field);
        }
    } = (RenderingServer.ShadowCastingSetting)(-1);

    protected virtual void OnMeshChanged()
    {

    }
    /// <summary>
    /// Called after the instance's base mesh changed (this resets surface overrides, blend shape weights, etc)
    /// </summary>
    protected virtual void OnBaseChanged()
    {

    }
    protected virtual void OnMeshAssetChanged()
    {
        UpdateMaterials();
    }
    public override void Cleanup()
    {
        base.Cleanup();
        Mesh = null;
        Materials = [];
        WatchMaterials();
        _currentBase = null;
    }
}
