// ShaderIdentityResolver.cs
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, as a brute-force experiment. See
// SHADER_IDENTITY.md in the repo root for the finding this implements.
//
// What this file owns:
//   Turning a raw Renderite ShaderUpload.file string into a shader name
//   from this repo's hand-ported library (Resources/Shaders/*.gdshader)
//   plus any keywords we can recover with confidence, WITHOUT the
//   ResoniteModLoader patch mod.
//
// Where inputs come from:
//   MaterialManager.Handle(ShaderUpload) passes command.file here.
//   Unpatched, that field is an on-disk path to a Unity AssetBundle
//   containing the compiled shader variant (see SHADER_IDENTITY.md).
//   With the old mod installed it is "<ShaderName> <keyword> ...".
//   Both shapes are accepted, so the mod becomes optional, not required.
//
// Where outputs go:
//   MaterialManager loads Resources/Shaders/<ShaderName>.gdshader,
//   prepends "#define <keyword>" for Keywords, and falls back to
//   Resources/Shaders/Fallback.gdshader when IsFallback is true.
//
// Deliberately dependency-free (System.* only, no Godot, no
// Renderite.Shared) so it can be unit-tested standalone today and
// moved into a Rust GDExtension later without changing its contract:
// string in, (name, keywords, source) out. The bundle-parsing step is
// the part a Rust extension would eventually do properly (full
// UnityFS/SerializedFile/TypeTree parse); here it is a strings scan.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Renderite.Godot.Source;

/// <summary>Result of resolving one ShaderUpload.file value.</summary>
public sealed class ResolvedShader
{
    /// <summary>Library shader name, e.g. "PBSMetallic". "Fallback" if unknown.</summary>
    public string ShaderName = "Fallback";
    /// <summary>
    /// The host shader's own name before family approximation,
    /// e.g. "pbsvertexcolormetallic" approximated by PBSMetallic.
    /// Material keyword inference reads variant hints (vertex
    /// colors, overlay) from this. Empty when unknown.
    /// </summary>
    public string OriginalName = "";
    /// <summary>Keywords safe to turn into #define lines.</summary>
    public string[] Keywords = Array.Empty<string>();
    /// <summary>
    /// Keywords found inside the bundle bytes. NOT applied by default:
    /// a serialized Unity Shader lists every keyword it uses, not only
    /// the enabled ones, so applying these could enable mutually
    /// exclusive variants. Logged for diagnosis; see SHADER_IDENTITY.md.
    /// </summary>
    public string[] BundleKeywords = Array.Empty<string>();
    /// <summary>How identity was recovered (for logs and tests).</summary>
    public string Source = "fallback";
    /// <summary>The raw file value, untouched.</summary>
    public string RawFile = "";
    /// <summary>True when ShaderName is the generic fallback.</summary>
    public bool IsFallback = true;
    /// <summary>Human-readable note for the log line.</summary>
    public string Detail = "";
}

public static class ShaderIdentityResolver
{
    // The hand-ported library in Resources/Shaders/. Keep in sync when
    // adding a .gdshader; MaterialManager could enumerate the folder,
    // but a literal list keeps this file testable without Godot.
    public static readonly string[] LibraryShaders =
    {
        "Blur", "ChannelMatrix", "DEBUGNULL", "Debug", "GammaMaterial",
        "GetDepth", "Grayscale", "HSV_Material", "InvertMaterial", "Null",
        "PBSDualSided", "PBSMetallic", "PixelateMaterial", "Posterize",
        "TextUnlit", "TextureDebug", "Threshold", "UI_TextUnlit",
        "UI_Unlit", "UVRect", "Unlit", "UnlitDistanceLerp",
    };

    // Keyword universe for the bundle strings scan. Seeded from the
    // PBSMetallic metadata example in WRITING_SHADERS.md plus common
    // Unity/Resonite keywords. Only used for BundleKeywords reporting.
    private static readonly string[] KnownKeywords =
    {
        "_NORMALMAP", "_ALPHATEST_ON", "_ALPHABLEND_ON",
        "_ALPHAPREMULTIPLY_ON", "_EMISSION", "_METALLICGLOSSMAP",
        "_DETAIL_MULX2", "_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A",
        "_SPECULARHIGHLIGHTS_OFF", "_GLOSSYREFLECTIONS_OFF",
        "_PARALLAXMAP", "_SPECULAR_SETUP", "_GLOSSINESS_FROM_METALLIC",
        "_DETAIL_SCALED", "_RECTCLIP", "_CLIPPING", "_ZWRITE_ON",
    };

    private static readonly Regex KeywordToken =
        new(@"^_[A-Z0-9_]+$", RegexOptions.Compiled);
    private static readonly Regex ContainerShader =
        new(@"[A-Za-z0-9_./\\-]+\.shader\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex ShaderLabName =
        new(@"Shader\s+""([^""]+)""", RegexOptions.Compiled);

    /// <summary>Normalize for matching: lowercase, strip separators.</summary>
    public static string Normalize(string name) =>
        new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string MatchLibrary(string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return null;
        var stem = candidate.Trim();
        if (stem.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
            stem = stem[..^".shader".Length];
        var norm = Normalize(stem);
        return LibraryShaders.FirstOrDefault(s => Normalize(s) == norm);
    }

    // Explicit approximations, from the 90-bundle inventory in
    // SHADER_IDENTITY.md: unported shaders whose semantics are simple
    // enough for an honest stand-in shader in Resources/Shaders/
    // (Fresnel, Wireframe, Matcap, Projection360, ProceduralSkybox,
    // Reflection, Refract — each file says APPROXIMATION, not port)
    // or an existing cousin (Blur, UI_Unlit). Keys are Normalize()d
    // bundle names. These are deliberately NOT in LibraryShaders:
    // resolving through here logs as an approximation, never as an
    // exact port.
    private static readonly Dictionary<string, string> ExplicitApproximations = new()
    {
        ["fresnel"] = "Fresnel",
        ["overlayfresnel"] = "Fresnel",
        ["wireframe"] = "Wireframe",
        ["wireframedoublesided"] = "Wireframe",
        ["matcap"] = "Matcap",
        ["projection360"] = "Projection360",
        ["proceduralskybox"] = "ProceduralSkybox",
        ["reflection"] = "Reflection",
        ["refract"] = "Refract",
        ["blurperobject"] = "Blur",
        ["legacycirclesegment"] = "UI_Unlit",
    };

    // Family approximation: an unported shader that is clearly a PBS or
    // unlit variant renders recognizably through a cousin instead of
    // magenta. This is a brute-force readability choice, logged as such.
    private static string ApproximateFamily(string candidate)
    {
        var norm = Normalize(candidate);
        if (ExplicitApproximations.TryGetValue(norm, out var explicitHit))
            return explicitHit;
        if (norm.StartsWith("pbs")) return "PBSMetallic";
        if (norm.StartsWith("ui") && norm.Contains("text")) return "UI_TextUnlit";
        if (norm.StartsWith("ui")) return "UI_Unlit";
        if (norm.Contains("text")) return "TextUnlit";
        if (norm.Contains("unlit")) return "Unlit";
        if (norm.Contains("toon")) return "PBSMetallic";
        return null;
    }

    /// <summary>
    /// Resolve one ShaderUpload.file value.
    /// readFile is injectable for tests; default reads from disk and
    /// returns null when the path does not exist or cannot be read.
    /// </summary>
    public static ResolvedShader Resolve(string file, Func<string, byte[]> readFile = null,
        Func<string, NativeIdentity> nativeResolve = null)
    {
        var result = new ResolvedShader { RawFile = file ?? "" };
        if (string.IsNullOrWhiteSpace(file))
        {
            result.Detail = "empty file field";
            return result;
        }
        var trimmed = file.Trim();

        // Shape 1: the old mod's format, "<ShaderName> <keyword> ...",
        // or a bare library name. First token is a known shader and
        // every remaining token is keyword-shaped.
        var tokens = trimmed.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var modName = MatchLibrary(tokens[0]);
        if (modName != null && tokens.Skip(1).All(t => KeywordToken.IsMatch(t)))
        {
            result.ShaderName = modName;
            result.OriginalName = tokens[0];
            result.Keywords = tokens.Skip(1).ToArray();
            result.Source = tokens.Length > 1 ? "mod-format" : "bare-name";
            result.IsFallback = false;
            result.Detail = "name and keywords carried in the file field itself";
            return result;
        }

        // Shape 2: a path (the unpatched stock-host shape). The file
        // name itself sometimes carries the stem; check before reading.
        var fileName = trimmed.Replace('\\', '/').Split('/').Last();
        var stemName = MatchLibrary(fileName);
        if (stemName != null)
        {
            result.ShaderName = stemName;
            result.Source = "path-stem";
            result.IsFallback = false;
            result.Detail = "shader stem matched from the bundle file name";
            return result;
        }

        // Shape 3a: the Rust UnityFS parser (native/shader-identity).
        // Real bundles are LZMA/LZ4-compressed, so identity strings are
        // not in the clear; decompressing first is the whole point.
        // Null (library missing, bundle unreadable) falls through to
        // the strings scan below, then to the magenta fallback.
        NativeIdentity native = null;
        try { native = (nativeResolve ?? NativeShaderIdentity.TryResolve)(trimmed); }
        catch { /* native identity is best-effort, never fatal */ }
        if (native != null && !string.IsNullOrWhiteSpace(native.Name))
        {
            result.BundleKeywords = native.KeywordsPresent ?? Array.Empty<string>();
            result.OriginalName = native.Name;
            var nativeHit = MatchLibrary(native.Name);
            var variantNote = string.IsNullOrEmpty(native.Variant)
                ? "" : $" variant {native.Variant}";
            if (nativeHit != null)
            {
                result.ShaderName = nativeHit;
                result.Source = "rust-unityfs";
                result.IsFallback = false;
                result.Detail = $"Rust UnityFS parser: container '{native.Container}'{variantNote}";
                return result;
            }
            var nativeApprox = ApproximateFamily(native.Name);
            if (nativeApprox != null)
            {
                result.ShaderName = nativeApprox;
                result.Source = "rust-unityfs-family-approximation";
                result.IsFallback = false;
                result.Detail = $"Rust UnityFS parser: unported '{native.Name}'{variantNote} approximated by {nativeApprox}";
                return result;
            }
            result.Detail = $"Rust UnityFS parser: '{native.Name}'{variantNote} is not in the library";
            return result;
        }

        // Shape 3: read the bundle at that path and scan its strings
        // for the AssetBundle container entry (".../<name>.shader")
        // or a ShaderLab declaration (Shader "<name>"). This is the
        // no-mod identity recovery. A full UnityFS parse would be
        // exact; a strings scan is the brute-force version.
        byte[] bytes = null;
        try { bytes = (readFile ?? DefaultReadFile)(trimmed); }
        catch { /* unreadable path: fall through to fallback */ }
        if (bytes != null && bytes.Length > 0)
        {
            var text = ExtractAsciiStrings(bytes);
            result.BundleKeywords = KnownKeywords
                .Where(k => Regex.IsMatch(text, $@"(?<![A-Z0-9_]){Regex.Escape(k)}(?![A-Z0-9_])"))
                .ToArray();

            foreach (Match m in ContainerShader.Matches(text))
            {
                var leaf = m.Value.Replace('\\', '/').Split('/').Last();
                var hit = MatchLibrary(leaf);
                if (hit != null)
                {
                    result.ShaderName = hit;
                    result.Source = "bundle-container";
                    result.IsFallback = false;
                    result.Detail = $"container entry '{m.Value}' in bundle at path";
                    return result;
                }
            }
            foreach (Match m in ShaderLabName.Matches(text))
            {
                var leaf = m.Groups[1].Value.Split('/').Last();
                var hit = MatchLibrary(leaf);
                if (hit != null)
                {
                    result.ShaderName = hit;
                    result.Source = "bundle-shaderlab-name";
                    result.IsFallback = false;
                    result.Detail = $"ShaderLab name '{m.Groups[1].Value}' in bundle at path";
                    return result;
                }
            }
            // Bundle read fine but no library shader inside: try a
            // family approximation from any container entry found.
            var anyContainer = ContainerShader.Match(text);
            if (anyContainer.Success)
            {
                var leaf = anyContainer.Value.Replace('\\', '/').Split('/').Last();
                var approx = ApproximateFamily(leaf);
                if (approx != null)
                {
                    result.ShaderName = approx;
                    result.OriginalName = leaf;
                    result.Source = "bundle-family-approximation";
                    result.IsFallback = false;
                    result.Detail = $"unported '{leaf}' approximated by {approx}";
                    return result;
                }
                result.Detail = $"bundle container '{anyContainer.Value}' is not in the library";
                return result;
            }
            result.Detail = "bundle at path contained no .shader container entry";
            return result;
        }

        // Shape 4: path-like but unreadable here (different machine,
        // cache miss, or a resdb hash). Family approximation from the
        // file name is the last readable option before magenta.
        var approxFromName = ApproximateFamily(fileName);
        if (approxFromName != null && fileName.Any(char.IsLetter))
        {
            result.ShaderName = approxFromName;
            result.OriginalName = fileName;
            result.Source = "path-family-approximation";
            result.IsFallback = false;
            result.Detail = $"unreadable path, '{fileName}' approximated by {approxFromName}";
            return result;
        }

        result.Detail = "no identity recoverable from file field or bundle";
        return result;
    }

    private static byte[] DefaultReadFile(string path)
    {
        // Cap the read: shader bundles are small; a huge file at this
        // path is not a shader bundle and should not stall a frame.
        const long maxBytes = 32L * 1024 * 1024;
        var info = new FileInfo(path);
        if (!info.Exists || info.Length > maxBytes) return null;
        return File.ReadAllBytes(path);
    }

    // Printable-ASCII runs, space-joined. Unity serialized data stores
    // container paths and names as plain strings, so this recovers
    // them without parsing UnityFS block compression. Note: if the
    // bundle's blocks are LZ4-compressed, strings may not appear in
    // the clear; that failure mode lands in the fallback and is
    // documented in SHADER_IDENTITY.md as the main unverified risk.
    public static string ExtractAsciiStrings(byte[] bytes)
    {
        var sb = new StringBuilder(bytes.Length / 4);
        var run = new StringBuilder();
        foreach (var b in bytes)
        {
            if (b >= 0x20 && b < 0x7f) run.Append((char)b);
            else
            {
                if (run.Length >= 4) { sb.Append(run); sb.Append('\n'); }
                run.Clear();
            }
        }
        if (run.Length >= 4) sb.Append(run);
        return sb.ToString();
    }
}
