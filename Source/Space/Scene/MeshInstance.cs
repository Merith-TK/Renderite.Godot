using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Shared;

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
    /// <summary>
    /// By material index, can be shorter than Materials or contain null
    /// </summary>
    public PropertyBlock[] PropertyBlocks = [];

    private List<(MaterialInstance material, PropertyBlock block)> _acquired = [];
    private void SetMaterials(Action<List<Rid>> apply)
    {
        var previous = _acquired;
        _acquired = Materials.Select((material, i) => (material, PropertyBlocks.ElementAtOrDefault(i))).Where(i => i.material is not null).ToList();
        apply(Materials.Select((material, i) => material?.Acquire(PropertyBlocks.ElementAtOrDefault(i)) ?? new Rid()).ToList());
        //only now, so materials that are still used aren't made again
        foreach (var (material, block) in previous) material.Release(block);
    }
    public int SortingOrder { get; private set; }
    private bool _overlay;
    private bool IsOrdered => SortingOrder != 0 || _overlay;

    public void SetSortingOrder(int order, bool overlay)
    {
        SortingOrder = order;
        _overlay = overlay;
    }

    /// <summary>
    /// Draw order in the form godot supports: transparent objects are sorted by distance minus this offset, back to front. It
    /// only affects sorting. Like in unity the sorting order wins over the distance. A step of 512
    /// is more than the distances between UI, and the largest where floats are still exact enough for layer, the position among
    /// the surfaces of the same mesh. The overlay (dash) comes after the world, whose UI only uses negative orders too
    /// </summary>
    private float SortingOffset(int layer) =>
        IsOrdered ? (SortingOrder + (_overlay ? 32768f : 0f)) * 512f + layer : layer / 4096f;

    private MaterialInstance[] _watchedMaterials = [];
    private Rid? _currentBase;

    /// <summary>
    /// The mesh variant the materials need (see MeshAsset.GetVariantMesh). There's only one mesh per instance, so if
    /// materials disagree the first one that needs a variant wins
    /// </summary>
    public MeshVariant MeshVariant =>
        Materials.Select(i => i?.MeshVariant ?? MeshVariant.Default).FirstOrDefault(i => i is not MeshVariant.Default);

    //materials change on other threads, but layers can only be changed on the main thread
    private static readonly ConcurrentQueue<MeshInstance> Changed = new();
    public static void RefreshChanged()
    {
        while (Changed.TryDequeue(out var mesh))
            if (mesh.Initialized) mesh.UpdateMaterials();
    }
    private static bool IsMainThread => OS.GetThreadCallerId() == OS.GetMainThreadId();

    //godot sorts whole objects, so if the order of the surfaces matters each is drawn by an instance of its own
    private Rid[] _layers = [];
    protected virtual bool CanSplitLayers => true;
    private int LayerCount => Mesh is null || !CanSplitLayers ? 0 : Mathf.Max(Mesh.SurfaceCount, Materials.Length);
    private bool NeedsLayers() => LayerCount > 1 && (IsOrdered || Materials.Count(IsTransparent) > 1);
    private static bool IsTransparent(MaterialInstance material) => material is not null && (material.RenderQueue > 2500 || material.Type is MaterialRenderType.Transparent);

    public void UpdateMaterials()
    {
        if (!IsMainThread)
        {
            Changed.Enqueue(this);
            return;
        }
        if (InstanceRid != NullRid)
        {
            if (SortingOrder != 0)
                foreach (var mat in Materials)
                    if (mat is not null) mat.IgnorePriority = true;
            if (NeedsLayers())
            {
                UpdateLayers();
                return;
            }
            ClearLayers();
            RenderingServer.InstanceSetPivotData(InstanceRid, SortingOffset(0), !IsOrdered);
        }
        WatchMaterials();
        UpdateBase();
        if (!InstanceValid) return;
        var matCount = Mathf.Min(Mesh.SurfaceCount, MeshAsset.MaxSurfaces);
        SetMaterials(materials =>
        {
            for (var i = 0; i < matCount; i++) RenderingServer.InstanceSetSurfaceOverrideMaterial(InstanceRid, i, materials.ElementAtOrDefault(i));
        });
    }

    private void UpdateLayers()
    {
        WatchMaterials();
        if (!InstanceValid) return;
        var count = LayerCount;
        if (_layers.Length != count)
        {
            ClearLayers();
            _layers = new Rid[count];
            for (var i = 0; i < count; i++)
            {
                _layers[i] = RenderingServer.InstanceCreate();
                RenderingServer.InstanceSetScenario(_layers[i], Main.Scenario);
                RenderingServer.InstanceGeometrySetCastShadowsSetting(_layers[i], ShadowCasting);
            }
            _currentBase = NullRid;
            RenderingServer.InstanceSetBase(InstanceRid, NullRid);
            UpdateTransform();
            OnVisibilityChanged();
            UpdateLayerMask();
        }
        //unity sorts the materials of a renderer by queue, then in the order they're assigned
        var order = Enumerable.Range(0, count).OrderBy(i => Materials.ElementAtOrDefault(i)?.RenderQueue ?? 0).ToArray();
        var surfaces = Mesh.SurfaceCount;
        SetMaterials(materials =>
        {
            for (var position = 0; position < count; position++)
            {
                var layer = order[position];
                //materials beyond the last surface draw that one again, also like unity
                RenderingServer.InstanceSetBase(_layers[layer], Mesh.GetLayerMesh(MeshVariant, Mathf.Min(layer, surfaces - 1)));
                RenderingServer.InstanceSetSurfaceOverrideMaterial(_layers[layer], 0, materials.ElementAtOrDefault(layer));
                RenderingServer.InstanceSetPivotData(_layers[layer], SortingOffset(position), !IsOrdered);
            }
        });
    }
    private void ClearLayers()
    {
        if (_layers.Length == 0) return;
        foreach (var layer in _layers) RenderingServer.FreeRid(layer);
        _layers = [];
        _currentBase = null; //force the base to be set again
    }
    protected override void UpdateTransform()
    {
        base.UpdateTransform();
        foreach (var layer in _layers) RenderingServer.InstanceSetTransform(layer, Base.GlobalTransform);
    }
    protected override void UpdateLayerMask()
    {
        RenderingServer.InstanceSetLayerMask(InstanceRid, Base.LayerMask);
        foreach (var layer in _layers) RenderingServer.InstanceSetLayerMask(layer, Base.LayerMask);
    }
    protected override void OnVisibilityChanged()
    {
        base.OnVisibilityChanged();
        foreach (var layer in _layers) RenderingServer.InstanceSetVisible(layer, Base.IsVisibleInTree());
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
            foreach (var layer in _layers) RenderingServer.InstanceGeometrySetCastShadowsSetting(layer, field);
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
        ClearLayers();
        Mesh = null;
        Materials = [];
        PropertyBlocks = [];
        SetMaterials(_ => { });
        WatchMaterials();
        _currentBase = null;
    }
}
