using System;
using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source;

// One host material property block: per-renderer overrides (UIX
// _Rect clip, tint/alpha) Unity applies via SetPropertyBlock.
// Stored state plus a change signal; PropertyBlockManager
// materializes override RIDs from it. See docs/no-mod-rendering.md.
// Written by Lantern (AI) at Zach's direction.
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
