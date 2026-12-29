using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Renderite.Godot.Source;

/// <summary>
/// Finds out which shader the host means without the mod. The host sends the path of unity's compiled shader then, instead of the name
/// and the enabled keywords. That file contains the path it was made from, ".../version_variant/name.shader", and each bit of
/// the variant is one of the shader's keywords (Elements.Assets.ShaderMetadata.GetVariantIndex)
/// </summary>
public static partial class ShaderIdentity
{
    private record Entry(string Name, string Version, string Keywords);

    private static readonly Dictionary<string, Entry> Entries = GetTable().ToDictionary(i => i.Name, StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"(?:^|/)(?<version>[^/]+)_(?<variant>[0-9a-fA-F]{8})/(?<name>[^/\\]+)\.shader$")]
    private static partial Regex ShaderPath();

    /// <summary>
    /// The mod's text starts with the name of a shader, that's never a full path
    /// </summary>
    public static bool IsFile(string file) => Path.IsPathRooted(file);

    /// <summary>
    /// The text that the mod would have sent: "Name KEYWORD1 KEYWORD2". Never throws, a shader that can't be found gets a name that doesn't
    /// exist. warning is what went wrong, once for each shader
    /// </summary>
    public static string Resolve(string file, out string warning)
    {
        warning = null;
        string path;
        try
        {
            path = UnityBundle.FindShaderPath(file, ShaderPath().IsMatch);
        }
        catch (Exception ex)
        {
            warning = $"Can't read the shader file {Path.GetFileName(file)}: {ex.Message}";
            return "Unknown ";
        }
        if (path is null)
        {
            warning = $"The shader file {Path.GetFileName(file)} doesn't contain a name";
            return "Unknown ";
        }

        var match = ShaderPath().Match(path);
        var (name, version) = (match.Groups["name"].Value, match.Groups["version"].Value);
        return Describe(name, version, Convert.ToUInt32(match.Groups["variant"].Value, 16), out warning);
    }

    private static string Describe(string name, string version, uint variant, out string warning)
    {
        warning = null;
        if (!Entries.TryGetValue(name, out var entry))
        {
            Warn(ref warning, name, $"The shader {name} is new, its keywords are unknown. ShaderKeywordTable.cs needs an update");
            return name + " ";
        }
        var keywords = entry.Keywords.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var text = new StringBuilder(entry.Name).Append(' ');
        text.AppendJoin(' ', keywords.Where((_, i) => (variant >> i & 1) != 0));
        if (keywords.Length < 32 && variant >> keywords.Length != 0)
            Warn(ref warning, name, $"The shader {entry.Name} has keywords that aren't in ShaderKeywordTable.cs, it may look wrong");
        else if (version != entry.Version)
            Warn(ref warning, name, $"The shader {entry.Name} has another version than ShaderKeywordTable.cs, its keywords may be wrong");
        return text.ToString();
    }

    private static readonly ConcurrentDictionary<string, bool> Warned = new();
    private static void Warn(ref string warning, string name, string text)
    {
        if (Warned.TryAdd(name, true)) warning = text;
    }
}
