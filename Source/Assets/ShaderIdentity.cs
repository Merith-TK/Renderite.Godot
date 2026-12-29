// ShaderIdentity: one resolved shader identity (library name, host
// original name, variant, source). Hints inference needs (vertex
// colors, overlay) are derived once here, not re-parsed downstream.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;

namespace Renderite.Godot.Source;

public readonly struct ShaderIdentity
{
    /// <summary>Library shader in use, e.g. "PBSMetallic"; "Fallback" if unknown.</summary>
    public string Name { get; }
    /// <summary>Host shader name before approximation, e.g. "pbsvertexcolormetallic".</summary>
    public string OriginalName { get; }
    /// <summary>Bundle variant suffix, e.g. "00000040"; empty when not from a bundle.</summary>
    public string Variant { get; }
    /// <summary>How identity was recovered (logs and tests).</summary>
    public string Source { get; }
    /// <summary>Keywords the host/mod actually supplied, safe as #defines.</summary>
    public string[] Keywords { get; }
    public bool IsFallback { get; }
    /// <summary>Human-readable note for the log line.</summary>
    public string Detail { get; }
    /// <summary>The raw ShaderUpload.file value, untouched.</summary>
    public string RawFile { get; }
    /// <summary>Original name marks a vertex-color variant.</summary>
    public bool VertexColored { get; }
    /// <summary>Original name marks an overlay variant.</summary>
    public bool IsOverlay { get; }

    public ShaderIdentity(string name, string originalName, string variant,
        string source, string[] keywords, bool isFallback, string detail, string rawFile)
    {
        Name = name ?? "Fallback";
        OriginalName = originalName ?? "";
        Variant = variant ?? "";
        Source = source ?? "fallback";
        Keywords = keywords ?? Array.Empty<string>();
        IsFallback = isFallback;
        Detail = detail ?? "";
        RawFile = rawFile ?? "";
        var normalized = ShaderIdentityResolver.Normalize(OriginalName);
        VertexColored = normalized.Contains("vertexcolor");
        IsOverlay = normalized.StartsWith("overlay");
    }

    public static ShaderIdentity Fallback(string originalName, string variant,
        string detail, string rawFile) =>
        new("Fallback", originalName, variant, "fallback",
            Array.Empty<string>(), true, detail, rawFile);
}
