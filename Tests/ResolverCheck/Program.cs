// ResolverCheck: standalone check for shader identity resolution
// and keyword inference. No Resonite, no Godot: synthetic
// ShaderUpload.file values and faked Rust parser results.
// Run: dotnet run --project Tests/ResolverCheck
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using Renderite.Godot.Source;

var checks = 0;
var failures = 0;

// The library as ShaderUploadHandler enumerates it from
// Resources/Shaders/: exact ports plus approximation stand-ins.
ShaderIdentityResolver.ConfigureLibrary(new[]
{
    "Blur", "ChannelMatrix", "DEBUGNULL", "Debug", "Fallback",
    "Fresnel", "GammaMaterial", "GetDepth", "Grayscale",
    "HSV_Material", "InvertMaterial", "Matcap", "Null",
    "PBSDualSided", "PBSMetallic", "PixelateMaterial", "Posterize",
    "ProceduralSkybox", "Projection360", "Reflection", "Refract",
    "ResoniteSky", "TextUnlit", "TextureDebug", "Threshold",
    "UI_TextUnlit", "UI_Unlit", "UVRect", "Unlit",
    "UnlitDistanceLerp", "Wireframe",
});

void Check(string label, ShaderIdentity r, string name, string source,
           string[] keywords = null, bool fallback = false)
{
    checks++;
    var ok = r.Name == name && r.Source == source && r.IsFallback == fallback
        && string.Join(" ", r.Keywords) == string.Join(" ", keywords ?? Array.Empty<string>());
    if (!ok)
    {
        failures++;
        Console.WriteLine($"FAIL {label}: got name={r.Name} source={r.Source} " +
            $"fallback={r.IsFallback} keywords=[{string.Join(" ", r.Keywords)}] detail={r.Detail}");
    }
    else Console.WriteLine($"ok   {label}: {r.Name} via {r.Source}");
}

NativeIdentity FakeNamed(string name, string variant = "00000000") => new NativeIdentity
{
    Name = name,
    Container = $"assets/staging/0/standalonewindows64/abc_{variant}/{name}.shader",
    Variant = variant,
    UnityVersion = "2019.4.19f1",
    Detail = "container entry in decompressed UnityFS payload",
};
NativeIdentity NoNative(string path) => null;

// Mod format still works, keywords applied; bare name too.
Check("mod-format PBS", ShaderIdentityResolver.Resolve("PBSMetallic _NORMALMAP _EMISSION", NoNative),
    "PBSMetallic", "mod-format", new[] { "_NORMALMAP", "_EMISSION" });
Check("bare name", ShaderIdentityResolver.Resolve("Unlit", NoNative), "Unlit", "bare-name");
// Approximation stand-ins are not exact library shaders: a bare
// "Fresnel" must not masquerade as an exact port.
Check("bare approximation name fallback",
    ShaderIdentityResolver.Resolve("Fresnel", NoNative),
    "Fallback", "fallback", fallback: true);
// Path stem carries identity, native parser never needed.
Check("path stem", ShaderIdentityResolver.Resolve(@"C:\Resonite\Cache\PBSMetallic", NoNative),
    "PBSMetallic", "path-stem");
// Missing native library: path uploads fall back (magenta, loud in
// the renderer), never crash. This is the deleted strings-scan
// path's replacement behavior.
Check("missing native fallback", ShaderIdentityResolver.Resolve("/cache/shader_a", NoNative),
    "Fallback", "fallback", fallback: true);
Check("unreadable family path fallback",
    ShaderIdentityResolver.Resolve("/elsewhere/PBS_Specular_bundle", NoNative),
    "Fallback", "fallback", fallback: true);
// resdb hash shape: not resolvable renderer-side, fallback.
Check("resdb hash fallback",
    ShaderIdentityResolver.Resolve("resdb:///l7mJJ-tb5w3jxrflBDYaY7aOlxY.unityshader", NoNative),
    "Fallback", "fallback", fallback: true);
Check("empty fallback", ShaderIdentityResolver.Resolve("", NoNative),
    "Fallback", "fallback", fallback: true);
Check("null fallback", ShaderIdentityResolver.Resolve(null, NoNative),
    "Fallback", "fallback", fallback: true);
// Mod format with an unported name: fallback naming the shader.
var unknownMod = ShaderIdentityResolver.Resolve("SomeNewShader _EMISSION", NoNative);
Check("mod-format unknown name fallback", unknownMod, "Fallback", "fallback", fallback: true);
checks++;
if (unknownMod.OriginalName == "SomeNewShader")
    Console.WriteLine("ok   unknown mod shader named for the loud log");
else { failures++; Console.WriteLine($"FAIL unknown mod name: {unknownMod.OriginalName}"); }

// Rust parser result: exact match, variant carried on the identity,
// no keywords applied (present is not enabled).
var nativePbs = ShaderIdentityResolver.Resolve("/cache/real_bundle",
    _ => FakeNamed("pbsmetallic", "00000040"));
Check("rust-unityfs PBS", nativePbs, "PBSMetallic", "rust-unityfs");
checks++;
if (nativePbs.Keywords.Length == 0 && nativePbs.Variant == "00000040"
    && nativePbs.Detail.Contains("00000040"))
    Console.WriteLine("ok   rust-unityfs variant carried, no keywords applied");
else { failures++; Console.WriteLine("FAIL rust-unityfs variant/keyword handling"); }
// Stem normalization through the native path: ui_unlit -> UI_Unlit.
Check("rust-unityfs ui_unlit", ShaderIdentityResolver.Resolve("/cache/x",
    _ => FakeNamed("ui_unlit")), "UI_Unlit", "rust-unityfs");
// Family approximations stay logged as approximations.
Check("rust-unityfs toon approximation", ShaderIdentityResolver.Resolve("/cache/x",
    _ => FakeNamed("xiexe_toon")), "PBSMetallic", "rust-unityfs-family-approximation");
Check("rust-unityfs fresnel approximation", ShaderIdentityResolver.Resolve("/cache/x",
    _ => FakeNamed("fresnel")), "Fresnel", "rust-unityfs-family-approximation");

// Every explicit approximation from the 90-bundle inventory.
foreach (var (bundleName, standIn) in new[]
{
    ("overlayfresnel", "Fresnel"), ("wireframe", "Wireframe"),
    ("wireframedoublesided", "Wireframe"), ("matcap", "Matcap"),
    ("projection360", "Projection360"),
    ("proceduralskybox", "ProceduralSkybox"),
    ("reflection", "Reflection"), ("refract", "Refract"),
    ("blur_perobject", "Blur"), ("legacycirclesegment", "UI_Unlit"),
})
{
    Check($"explicit approximation {bundleName}",
        ShaderIdentityResolver.Resolve("/cache/whatever", _ => FakeNamed(bundleName)),
        standIn, "rust-unityfs-family-approximation");
}
Check("rust-unityfs unknown still fallback",
    ShaderIdentityResolver.Resolve("/cache/whatever", _ => FakeNamed("totally_unknown_thing")),
    "Fallback", "fallback", fallback: true);

// Identity hints derived once: vertex-color and overlay.
var vc = ShaderIdentityResolver.Resolve("/cache/whatever",
    _ => FakeNamed("pbsvertexcolormetallic"));
checks++;
if (vc.Name == "PBSMetallic" && vc.OriginalName == "pbsvertexcolormetallic"
    && vc.VertexColored && !vc.IsOverlay)
    Console.WriteLine("ok   vertex-color hint carried on identity");
else { failures++; Console.WriteLine($"FAIL vertex-color hint: {vc.Name} / {vc.OriginalName}"); }
var overlay = ShaderIdentityResolver.Resolve("/cache/whatever",
    _ => FakeNamed("overlayunlit"));
checks++;
if (overlay.Name == "Unlit" && overlay.IsOverlay && !overlay.VertexColored)
    Console.WriteLine("ok   overlay hint carried on identity");
else { failures++; Console.WriteLine($"FAIL overlay hint: {overlay.Name} / {overlay.OriginalName}"); }

// Native line parsing (the C ABI contract), good and bad shapes.
// The keywords field parses past without being consumed.
checks++;
var parsed = NativeShaderIdentity.ParseLine(
    "fresnel\tassets/x/fresnel.shader\t00000040\tINSTANCING_ON,UNITY_SINGLE_PASS_STEREO\t2019.4.19f1\tdetail");
if (parsed != null && parsed.Name == "fresnel" && parsed.Variant == "00000040"
    && NativeShaderIdentity.ParseLine("garbage") == null
    && NativeShaderIdentity.ParseLine("") == null)
    Console.WriteLine("ok   native line parse");
else { failures++; Console.WriteLine("FAIL native line parse"); }
// Missing native library: TryResolve returns null, never throws.
checks++;
try
{
    var missing = NativeShaderIdentity.TryResolve("/cache/does_not_exist");
    Console.WriteLine($"ok   native missing/unreadable returns {(missing == null ? "null" : "identity")}, no throw");
}
catch (Exception e) { failures++; Console.WriteLine($"FAIL native threw: {e.Message}"); }

// Keyword inference from property presence (the white-surface fix).
void CheckInfer(string label, string[] got, params string[] want)
{
    checks++;
    if (string.Join(" ", got) == string.Join(" ", want))
        Console.WriteLine($"ok   infer {label}: [{string.Join(" ", got)}]");
    else
    {
        failures++;
        Console.WriteLine($"FAIL infer {label}: got [{string.Join(" ", got)}] want [{string.Join(" ", want)}]");
    }
}
string[] Infer(string shader, string original, string[] textures,
               string[] values, bool cutout = false, bool outline = false) =>
    MaterialKeywordInference.Infer(
        new ShaderIdentity(shader, original, "", "test",
            Array.Empty<string>(), false, "", ""),
        MaterialPresence.From(textures, values, cutout, outline));

CheckInfer("unlit tex+color", Infer("Unlit", "unlit",
    new[] { "_Tex" }, new[] { "_Color" }), "_COLOR", "_TEXTURE");
CheckInfer("unlit empty", Infer("Unlit", "unlit",
    Array.Empty<string>(), Array.Empty<string>()));
CheckInfer("unlit cutout mask", Infer("Unlit", "unlit",
    new[] { "_Tex", "_MaskTex" }, new[] { "_Color" }, cutout: true),
    "_ALPHATEST", "_COLOR", "_MASK_TEXTURE_CLIP", "_TEXTURE");
CheckInfer("unlit mask mul", Infer("Unlit", "overlayunlit",
    new[] { "_MaskTex" }, Array.Empty<string>()), "_MASK_TEXTURE_MUL");
CheckInfer("pbs maps", Infer("PBSMetallic", "pbsmetallic",
    new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_EmissionMap" },
    new[] { "_Color", "_Metallic" }),
    "_EMISSION", "_METALLICGLOSSMAP", "_NORMALMAP");
// Emission only from the map, never from _EmissionColor alone.
CheckInfer("pbs emission color alone", Infer("PBSMetallic", "pbsmetallic",
    new[] { "_MainTex" }, new[] { "_EmissionColor" }));
CheckInfer("pbs vertex color", Infer("PBSMetallic",
    "pbsvertexcolormetallic", new[] { "_MainTex" },
    Array.Empty<string>()), "_VERTEXCOLORS");
CheckInfer("text msdf", Infer("TextUnlit", "textunlit",
    new[] { "_FontAtlas" }, Array.Empty<string>()), "MSDF");
CheckInfer("ui text outline", Infer("UI_TextUnlit", "ui_textunlit",
    new[] { "_FontAtlas" }, new[] { "_OutlineSize" }, outline: true),
    "MSDF", "OUTLINE");
CheckInfer("ui unlit cutout mask", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex", "_MaskTex" }, Array.Empty<string>(),
    cutout: true), "ALPHACLIP", "_MASK_TEXTURE_CLIP");
// _Rect presence turns RECTCLIP on (block-carried case is handled
// by the override material in PropertyBlockManager).
CheckInfer("ui unlit rectclip", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex" }, new[] { "_Rect" }), "RECTCLIP");
CheckInfer("ui text rectclip", Infer("UI_TextUnlit", "ui_textunlit",
    new[] { "_FontAtlas" }, new[] { "_Rect" }), "MSDF", "RECTCLIP");
CheckInfer("ui unlit no rect no clip", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex" }, Array.Empty<string>()));
CheckInfer("unknown shader", Infer("Fresnel", "fresnel",
    new[] { "_Tex" }, new[] { "_Color" }));

// MaterialPresence is a value: deriving does not mutate the source.
checks++;
var presence = MaterialPresence.Empty.WithTexture("_Tex", true);
var derived = presence.WithTexture("_Tex", false).WithValue("_Color");
if (presence.HasTexture("_Tex") && !presence.HasValue("_Color")
    && !derived.HasTexture("_Tex") && derived.HasValue("_Color"))
    Console.WriteLine("ok   material presence value semantics");
else { failures++; Console.WriteLine("FAIL material presence value semantics"); }

Console.WriteLine($"{checks} checks, {failures} failures");
return failures == 0 ? 0 : 1;
