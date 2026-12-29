using System;
using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source;

// One host material property block: per-renderer property overrides
// (UIX _Rect clip, tint/alpha overrides, ...) that Unity applies via
// Renderer.SetPropertyBlock(block, materialSlot).
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See MATERIALS.md.
//
// Godot has no property blocks, so MaterialManager materializes an
// override material RID per (material, block) pair: base material
// params first, block params on top, refreshed in place whenever
// either side changes. This class is just the block's stored state
// plus a change signal.
public class MaterialPropertyBlockInstance
{
    public readonly Dictionary<StringName, Variant> Values = new();
    public readonly Dictionary<int, TextureEntry> Textures = new();
    public event Action Changed = () => { };

    public void SetValue(StringName name, Variant value)
    {
        Values[name] = value;
        Changed.Invoke();
    }

    public void SetTexture(int propertyId, TextureEntry entry)
    {
        Textures[propertyId] = entry;
        Changed.Invoke();
    }

    public bool HasValue(string name) => Values.ContainsKey(name);
}
