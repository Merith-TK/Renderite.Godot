// PropertyBlockManager: material property blocks. Godot has none,
// so each (material, block) pair materializes one override material
// RID (base params, block params on top), refreshed in place when
// either side changes. UIX _Rect clip rides this path.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public class PropertyBlockManager
{
    public readonly Dictionary<int, MaterialPropertyBlockInstance> Registry = new();

    private class OverrideMaterial
    {
        public Rid Rid = RenderingServer.MaterialCreate();
        public ShaderInstance LastShader;
        public ShaderVariant LastVariant;
        public string LastDefinesKey;
    }
    private readonly Dictionary<(MaterialInstance, MaterialPropertyBlockInstance), OverrideMaterial> _overrides = new();
    // Debug-log state only; populated only when DebugLog is on.
    private readonly HashSet<string> _loggedProperties = new();
    private readonly HashSet<string> _loggedRectValues = new();

    public MaterialPropertyBlockInstance GetOrCreate(int assetId)
    {
        if (!Registry.TryGetValue(assetId, out var block))
            Registry[assetId] = block = new MaterialPropertyBlockInstance();
        return block;
    }

    public void Handle(UnloadMaterialPropertyBlock command)
    {
        // Overrides referencing the block keep their last params;
        // the host unloads only once renderers stop referencing it.
        Registry.Remove(command.assetId);
    }

    public Rid GetEffectiveMaterialRid(MaterialInstance material, MaterialPropertyBlockInstance block)
    {
        if (material is null) return new Rid();
        if (block is null) return material.MaterialRid;
        var key = (material, block);
        if (!_overrides.TryGetValue(key, out var entry))
        {
            entry = new OverrideMaterial();
            _overrides[key] = entry;
            void Refresh() => RefreshOverride(material, block, entry);
            material.Changed += Refresh;
            block.Changed += Refresh;
            Refresh();
        }
        return entry.Rid;
    }

    private void RefreshOverride(MaterialInstance material, MaterialPropertyBlockInstance block, OverrideMaterial entry)
    {
        // Block-carried _Rect implies RECTCLIP even when the base
        // material never saw _Rect (the usual UIX shape).
        var extra = block.HasValue("_Rect") ? new[] { "RECTCLIP" } : Array.Empty<string>();
        if (entry.LastShader is not null)
            entry.LastShader.Return(entry.LastVariant, entry.LastDefinesKey);
        entry.LastDefinesKey = material.ApplyTo(entry.Rid, extra);
        entry.LastShader = material.Shader;
        entry.LastVariant = material.Variant;
        foreach (var (name, value) in block.Values)
        {
            RenderingServer.MaterialSetParam(entry.Rid, name, value);
            if (DebugLog.Enabled && name == "_Rect" && _loggedRectValues.Count < 16 &&
                _loggedRectValues.Add(value.ToString()))
                DebugLog.Print($"[PropertyBlock] _Rect={value}");
        }
        foreach (var (id, texture) in block.Textures)
            MaterialInstance.ApplyTextureTo(entry.Rid, id, texture);
    }

    // One property update aimed at a block target. Reader position is
    // consumed exactly as the material path consumes it.
    public void ApplyUpdate(MaterialPropertyBlockInstance block,
        MaterialPropertyUpdateType updateType, int propertyId, ref MaterialUpdateReader reader)
    {
        var name = MaterialManager.PropertyIdMap[propertyId].ToString();
        if (DebugLog.Enabled && _loggedProperties.Add(name))
            DebugLog.Print($"[PropertyBlock] first seen property {name} ({updateType})");
        switch (updateType)
        {
            case MaterialPropertyUpdateType.SetFloat:
                block?.SetValue(name, reader.ReadFloat());
                break;
            case MaterialPropertyUpdateType.SetFloat4:
                block?.SetValue(name, reader.ReadVector());
                break;
            case MaterialPropertyUpdateType.SetFloat4x4:
                block?.SetValue(name, reader.ReadMatrix());
                break;
            case MaterialPropertyUpdateType.SetFloatArray:
                block?.SetValue(name, reader.AccessFloatArray().ToArray());
                break;
            case MaterialPropertyUpdateType.SetFloat4Array:
                block?.SetValue(name, reader.AccessVectorArray().ToArray());
                break;
            case MaterialPropertyUpdateType.SetTexture:
                block?.SetTexture(propertyId,
                    RendererManager.Instance.AssetManager.TextureManager.Texture2Ds.GetValueOrDefault(reader.ReadInt()));
                break;
        }
    }
}
