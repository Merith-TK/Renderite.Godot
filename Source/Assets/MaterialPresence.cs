// MaterialPresence: which properties the host has set on one
// material, as a value. This presence signal (ported from resolite)
// is the input keyword inference decides feature defines from.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System.Collections.Generic;

namespace Renderite.Godot.Source;

public readonly struct MaterialPresence
{
    private readonly HashSet<string> _textures;
    private readonly HashSet<string> _values;

    public bool Cutout { get; }
    public bool Outline { get; }

    private MaterialPresence(HashSet<string> textures, HashSet<string> values,
        bool cutout, bool outline)
    {
        _textures = textures;
        _values = values;
        Cutout = cutout;
        Outline = outline;
    }

    public static MaterialPresence Empty =>
        new(new HashSet<string>(), new HashSet<string>(), false, false);

    public static MaterialPresence From(IEnumerable<string> textures,
        IEnumerable<string> values, bool cutout = false, bool outline = false) =>
        new(new HashSet<string>(textures ?? []),
            new HashSet<string>(values ?? []), cutout, outline);

    public bool HasTexture(string name) => _textures?.Contains(name) ?? false;
    public bool HasValue(string name) => _values?.Contains(name) ?? false;

    public MaterialPresence WithTexture(string name, bool present)
    {
        if (HasTexture(name) == present) return this;
        var textures = new HashSet<string>(_textures ?? []);
        if (present) textures.Add(name); else textures.Remove(name);
        return new MaterialPresence(textures, _values, Cutout, Outline);
    }

    public MaterialPresence WithValue(string name, bool outline = false)
    {
        if (HasValue(name) && (!outline || Outline)) return this;
        var values = new HashSet<string>(_values ?? []);
        values.Add(name);
        return new MaterialPresence(_textures, values, Cutout, Outline || outline);
    }

    public MaterialPresence WithCutout(bool cutout) =>
        Cutout == cutout ? this
            : new MaterialPresence(_textures, _values, cutout, Outline);
}
