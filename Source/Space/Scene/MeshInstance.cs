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
            RenderingServer.InstanceSetBase(InstanceRid, Mesh?.AssetID ?? NullRid);
            UpdateMaterials();
            if (field is not null) field.MeshChanged += OnMeshAssetChanged;
            OnMeshChanged();
        }
    }
    public MaterialInstance[] Materials = [];
    // Per-slot property blocks, parallel to Materials (Unity:
    // SetPropertyBlock(block, slot)). Null entry = no override.
    public MaterialPropertyBlockInstance[] PropertyBlocks = [];

    public void UpdateMaterials()
    {
        if (!InstanceValid) return;
        var matCount = Mesh.SurfaceCount;
        for (var i = 0; i < matCount; i++)
        {
            var mat = Materials.ElementAtOrDefault(i);
            var block = PropertyBlocks.ElementAtOrDefault(i);
            var rid = mat is null
                ? new Rid()
                : RendererManager.Instance.AssetManager.MaterialManager
                    .PropertyBlockManager.GetEffectiveMaterialRid(mat, block);
            RenderingServer.InstanceSetSurfaceOverrideMaterial(InstanceRid, i, rid);
        }
    }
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
    protected virtual void OnMeshAssetChanged()
    {
        UpdateMaterials();
    }
    public override void Cleanup()
    {
        base.Cleanup();
        Mesh = null;
    }
}
