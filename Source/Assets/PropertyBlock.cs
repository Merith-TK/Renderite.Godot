using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source;

/// <summary>
/// Unity's MaterialPropertyBlock: replaces some properties of a material for one renderer, UI images get their texture this
/// way. Godot can't override textures per instance, so MaterialInstance makes a copy of the material for each block
/// </summary>
public class PropertyBlock
{
    //changed on another thread than materials are copied on
    private readonly ConcurrentDictionary<StringName, Variant> _values = new();
    private readonly Dictionary<int, (TextureEntry entry, Action<TextureEntry> handler)> _textures = new();

    public IReadOnlyDictionary<StringName, Variant> Values => _values;
    /// <summary>
    /// Packed ids of the assigned textures by property, see MaterialInstance.TextureIds
    /// </summary>
    public readonly ConcurrentDictionary<int, int> TextureIds = new();
    public event Action<PropertyBlock, StringName, Variant> Changed;

    public void SetValue(StringName name, Variant value)
    {
        _values[name] = value;
        Changed?.Invoke(this, name, value);
    }

    public void SetTexture(int id, TextureEntry entry)
    {
        ReleaseTexture(id);
        foreach (var (name, value) in MaterialInstance.TextureParameters(id, entry)) SetValue(name, value);
        if (entry is null) return;
        Action<TextureEntry> handler = changed =>
        {
            foreach (var (name, value) in MaterialInstance.FlagsParameters(id, changed)) SetValue(name, value);
        };
        entry.FlagsChanged += handler;
        _textures[id] = (entry, handler);
    }
    private void ReleaseTexture(int id)
    {
        if (_textures.Remove(id, out var old)) old.entry.FlagsChanged -= old.handler;
    }

    public void Cleanup()
    {
        foreach (var id in new List<int>(_textures.Keys)) ReleaseTexture(id);
    }
}
