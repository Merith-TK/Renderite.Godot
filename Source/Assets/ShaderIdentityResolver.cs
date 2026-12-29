// ShaderIdentityResolver: ShaderUpload.file -> ShaderIdentity,
// without the patches mod. Unpatched, file is a path to a UnityFS
// AssetBundle; the Rust parser (native/shader-identity) recovers the
// name. Dependency-free (System.* only) so the harness tests it alone.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Renderite.Godot.Source;

public static class ShaderIdentityResolver
{
    // Stand-in shaders in Resources/Shaders/: approximations, never
    // exact ports. Everything else enumerated in that folder is an
    // exact library shader. Fallback/ResoniteSky are not material
    // library shaders at all.
    private static readonly HashSet<string> ApproximationShaders = new()
    {
        "Fresnel", "Wireframe", "Matcap", "Projection360",
        "ProceduralSkybox", "Reflection", "Refract",
    };
    private static readonly HashSet<string> NonLibraryShaders = new()
    {
        "Fallback", "ResoniteSky",
    };

    // Enumerated library, set once at startup by ShaderUploadHandler
    // (Resources/Shaders/*.gdshader stems) so adding a shader file
    // needs no list edit here. Exact = enumerated minus the sets above.
    private static HashSet<string> _enumerated = new();
    private static Dictionary<string, string> _exactByNormalized = new();

    public static void ConfigureLibrary(IEnumerable<string> shaderStems)
    {
        _enumerated = new HashSet<string>(shaderStems ?? Array.Empty<string>());
        _exactByNormalized = _enumerated
            .Where(s => !ApproximationShaders.Contains(s) && !NonLibraryShaders.Contains(s))
            .ToDictionary(Normalize, s => s);
    }

    /// <summary>Normalize for matching: lowercase, strip separators.</summary>
    public static string Normalize(string name) =>
        new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string MatchExact(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return null;
        var stem = candidate.Trim();
        if (stem.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
            stem = stem[..^".shader".Length];
        return _exactByNormalized.GetValueOrDefault(Normalize(stem));
    }

    // Explicit approximations from the 90-bundle inventory
    // (docs/no-mod-rendering.md). Keys are Normalize()d bundle names;
    // resolving through here logs as approximation, never exact.
    // Probation (experimental, property names unverified): matcap,
    // reflection, refract, wireframe, wireframedoublesided.
    private static readonly Dictionary<string, string> ExplicitApproximations = new()
    {
        ["fresnel"] = "Fresnel",
        ["overlayfresnel"] = "Fresnel",
        ["proceduralskybox"] = "ProceduralSkybox",
        ["blurperobject"] = "Blur",
        ["projection360"] = "Projection360",
        ["legacycirclesegment"] = "UI_Unlit",
        // Probation approximations:
        ["wireframe"] = "Wireframe",
        ["wireframedoublesided"] = "Wireframe",
        ["matcap"] = "Matcap",
        ["reflection"] = "Reflection",
        ["refract"] = "Refract",
    };

    // Family approximation: an unported PBS/unlit/UI/text/toon variant
    // renders recognizably through a cousin instead of magenta.
    private static string ApproximateFamily(string candidate)
    {
        var norm = Normalize(candidate);
        string target = null;
        if (ExplicitApproximations.TryGetValue(norm, out var explicitHit))
            target = explicitHit;
        else if (norm.StartsWith("pbs")) target = "PBSMetallic";
        else if (norm.StartsWith("ui") && norm.Contains("text")) target = "UI_TextUnlit";
        else if (norm.StartsWith("ui")) target = "UI_Unlit";
        else if (norm.Contains("text")) target = "TextUnlit";
        else if (norm.Contains("unlit")) target = "Unlit";
        else if (norm.Contains("toon")) target = "PBSMetallic";
        // Only approximate through a shader that actually exists.
        return target != null && _enumerated.Contains(target) ? target : null;
    }

    private static readonly Regex KeywordToken =
        new(@"^_[A-Z0-9_]+$", RegexOptions.Compiled);

    /// <summary>
    /// Resolve one ShaderUpload.file value. nativeResolve is
    /// injectable for tests; default calls the Rust parser.
    /// </summary>
    public static ShaderIdentity Resolve(string file,
        Func<string, NativeIdentity> nativeResolve = null)
    {
        if (string.IsNullOrWhiteSpace(file))
            return ShaderIdentity.Fallback("", "", "empty file field", file ?? "");
        var trimmed = file.Trim();

        // Shape 1: the old mod's format, "<ShaderName> <keyword> ...",
        // or a bare library name. The mod stays optional, not required.
        var tokens = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Skip(1).All(t => KeywordToken.IsMatch(t)))
        {
            var modName = MatchExact(tokens[0]);
            if (modName != null)
                return new ShaderIdentity(modName, tokens[0], "",
                    tokens.Length > 1 ? "mod-format" : "bare-name",
                    tokens.Skip(1).ToArray(), false,
                    "name and keywords carried in the file field itself", file);
            if (tokens.Length > 1)
                return ShaderIdentity.Fallback(tokens[0], "",
                    $"'{tokens[0]}' is not in the library", file);
        }

        // Shape 2: a path whose file name carries the shader stem.
        var fileName = trimmed.Replace('\\', '/').Split('/').Last();
        var stemName = MatchExact(fileName);
        if (stemName != null)
            return new ShaderIdentity(stemName, fileName, "", "path-stem",
                Array.Empty<string>(), false,
                "shader stem matched from the bundle file name", file);

        // Shape 3: the Rust UnityFS parser. Real bundles are
        // LZMA/LZ4-compressed, so identity strings are not in the
        // clear; decompressing first is the whole point. Missing
        // library or unreadable bundle lands in the magenta fallback
        // (the caller logs that loudly, naming the shader if known).
        NativeIdentity native = null;
        try { native = (nativeResolve ?? NativeShaderIdentity.TryResolve)(trimmed); }
        catch { /* native identity is best-effort, never fatal */ }
        if (native == null || string.IsNullOrWhiteSpace(native.Name))
            return ShaderIdentity.Fallback("", native?.Variant ?? "",
                "native shader-identity parser unavailable or bundle unreadable", file);

        var variantNote = string.IsNullOrEmpty(native.Variant)
            ? "" : $" variant {native.Variant}";
        var exact = MatchExact(native.Name);
        if (exact != null)
            return new ShaderIdentity(exact, native.Name, native.Variant,
                "rust-unityfs", Array.Empty<string>(), false,
                $"Rust UnityFS parser: container '{native.Container}'{variantNote}", file);
        var approx = ApproximateFamily(native.Name);
        if (approx != null)
            return new ShaderIdentity(approx, native.Name, native.Variant,
                "rust-unityfs-family-approximation", Array.Empty<string>(), false,
                $"Rust UnityFS parser: unported '{native.Name}'{variantNote} approximated by {approx}", file);
        return ShaderIdentity.Fallback(native.Name, native.Variant,
            $"Rust UnityFS parser: '{native.Name}'{variantNote} is not in the library", file);
    }
}
