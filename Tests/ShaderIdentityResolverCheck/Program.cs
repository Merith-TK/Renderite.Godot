// Program.cs — standalone check for ShaderIdentityResolver.
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28. See SHADER_IDENTITY.md.
//
// No Resonite, no Godot: synthetic ShaderUpload.file values in the
// shapes documented in SHADER_IDENTITY.md, including fake AssetBundle
// bytes carrying a container entry. Run:
//   dotnet run --project Tests/ShaderIdentityResolverCheck
// Exit code 0 only when every check passes; the count is printed.

using System;
using System.Collections.Generic;
using System.Text;
using Renderite.Godot.Source;

var checks = 0;
var failures = 0;

void Check(string label, ResolvedShader r, string name, string source,
           string[] keywords = null, bool fallback = false)
{
    checks++;
    var ok = r.ShaderName == name && r.Source == source && r.IsFallback == fallback
        && string.Join(" ", r.Keywords) == string.Join(" ", keywords ?? Array.Empty<string>());
    if (!ok)
    {
        failures++;
        Console.WriteLine($"FAIL {label}: got name={r.ShaderName} source={r.Source} " +
            $"fallback={r.IsFallback} keywords=[{string.Join(" ", r.Keywords)}] detail={r.Detail}");
    }
    else Console.WriteLine($"ok   {label}: {r.ShaderName} via {r.Source}");
}

// Fake bundle bytes: UnityFS magic plus the strings a real serialized
// bundle carries in the clear (container path, keyword names).
byte[] FakeBundle(params string[] strings)
{
    var bytes = new List<byte>();
    bytes.AddRange(Encoding.ASCII.GetBytes("UnityFS\0"));
    foreach (var s in strings)
    {
        bytes.AddRange(new byte[] { 0, 0, 0, (byte)s.Length });
        bytes.AddRange(Encoding.ASCII.GetBytes(s));
        bytes.Add(0);
    }
    return bytes.ToArray();
}

var bundles = new Dictionary<string, byte[]>
{
    ["/cache/shader_a"] = FakeBundle(
        "assets/shaders/pbsmetallic.shader", "_NORMALMAP", "_EMISSION",
        "_ALPHATEST_ON", "_ALPHABLEND_ON"),
    ["/cache/shader_b"] = FakeBundle("assets/ui/ui_unlit.shader"),
    ["/cache/shader_c"] = FakeBundle("assets/shaders/xiexe_toon.shader"),
    ["/cache/shader_d"] = FakeBundle("assets/shaders/totally_unknown_thing.shader"),
    ["/cache/shader_e"] = FakeBundle("Shader \"Resonite/PBSMetallic\""),
    ["/cache/shader_f"] = FakeBundle("no shader strings here"),
};
byte[] Read(string path) => bundles.TryGetValue(path, out var b) ? b : null;

// 1. Old mod format still works, keywords applied.
Check("mod-format PBS", ShaderIdentityResolver.Resolve("PBSMetallic _NORMALMAP _EMISSION", Read),
    "PBSMetallic", "mod-format", new[] { "_NORMALMAP", "_EMISSION" });
// 2. Bare library name.
Check("bare name", ShaderIdentityResolver.Resolve("Unlit", Read), "Unlit", "bare-name");
// 3. Unpatched path, identity from bundle container entry.
var bundlePbs = ShaderIdentityResolver.Resolve("/cache/shader_a", Read);
Check("bundle container PBS", bundlePbs, "PBSMetallic", "bundle-container");
// 4. Bundle keywords are reported but NOT applied (mutual exclusion risk).
checks++;
if (bundlePbs.Keywords.Length == 0 && bundlePbs.BundleKeywords.Length >= 4)
    Console.WriteLine($"ok   bundle keywords reported not applied: [{string.Join(" ", bundlePbs.BundleKeywords)}]");
else { failures++; Console.WriteLine("FAIL bundle keywords handling"); }
// 5. Container stem normalization: ui_unlit -> UI_Unlit.
Check("bundle ui_unlit", ShaderIdentityResolver.Resolve("/cache/shader_b", Read),
    "UI_Unlit", "bundle-container");
// 6. Unported toon shader approximated by PBSMetallic, logged as such.
Check("bundle toon approximation", ShaderIdentityResolver.Resolve("/cache/shader_c", Read),
    "PBSMetallic", "bundle-family-approximation");
// 7. Unknown shader in bundle: magenta fallback, not a crash.
Check("bundle unknown fallback", ShaderIdentityResolver.Resolve("/cache/shader_d", Read),
    "Fallback", "fallback", fallback: true);
// 8. ShaderLab quoted name recovery.
Check("bundle shaderlab name", ShaderIdentityResolver.Resolve("/cache/shader_e", Read),
    "PBSMetallic", "bundle-shaderlab-name");
// 9. Bundle with no shader strings: fallback.
Check("bundle no strings fallback", ShaderIdentityResolver.Resolve("/cache/shader_f", Read),
    "Fallback", "fallback", fallback: true);
// 10. Path stem carries identity, bundle never read.
Check("path stem", ShaderIdentityResolver.Resolve(@"C:\Resonite\Cache\PBSMetallic", Read),
    "PBSMetallic", "path-stem");
// 11. Unreadable path with a recognizable family name.
Check("unreadable PBS path approximation",
    ShaderIdentityResolver.Resolve("/elsewhere/PBS_Specular_bundle", Read),
    "PBSMetallic", "path-family-approximation");
// 12. resdb hash shape: not resolvable renderer-side today, fallback.
Check("resdb hash fallback",
    ShaderIdentityResolver.Resolve("resdb:///l7mJJ-tb5w3jxrflBDYaY7aOlxY.unityshader", Read),
    "Fallback", "fallback", fallback: true);
// 13. Empty and null do not crash.
Check("empty fallback", ShaderIdentityResolver.Resolve("", Read),
    "Fallback", "fallback", fallback: true);
Check("null fallback", ShaderIdentityResolver.Resolve(null, Read),
    "Fallback", "fallback", fallback: true);
// 14. Mod format with an unported name does not masquerade as mod-format.
Check("mod-format unknown name fallback",
    ShaderIdentityResolver.Resolve("SomeNewShader _EMISSION", Read),
    "Fallback", "fallback", fallback: true);

// 15. Rust UnityFS parser result (faked): name matched, variant noted,
//     keywords-present reported not applied.
NativeIdentity FakeNative(string path) => path == "/cache/real_bundle"
    ? new NativeIdentity
    {
        Name = "pbsmetallic",
        Container = "assets/staging/2/standalonewindows64/abc_00000040/pbsmetallic.shader",
        Variant = "00000040",
        KeywordsPresent = new[] { "INSTANCING_ON" },
        UnityVersion = "2019.4.19f1",
        Detail = "container entry in decompressed UnityFS payload",
    }
    : null;
var nativePbs = ShaderIdentityResolver.Resolve("/cache/real_bundle", Read, FakeNative);
Check("rust-unityfs PBS", nativePbs, "PBSMetallic", "rust-unityfs");
checks++;
if (nativePbs.Keywords.Length == 0 && nativePbs.BundleKeywords.Length == 1
    && nativePbs.Detail.Contains("00000040"))
    Console.WriteLine("ok   rust-unityfs keywords reported not applied, variant in detail");
else { failures++; Console.WriteLine("FAIL rust-unityfs keyword/variant handling"); }
// 16. Rust parser identifies fresnel (the real sample): now an
//     explicit approximation (Fresnel.gdshader), not magenta. The
//     source string must keep saying approximation, never exact.
NativeIdentity FakeFresnel(string path) => new NativeIdentity
{
    Name = "fresnel",
    Container = "assets/staging/2/standalonewindows64/abc_00000040/fresnel.shader",
    Variant = "00000040",
    KeywordsPresent = new[] { "INSTANCING_ON", "UNITY_SINGLE_PASS_STEREO" },
    UnityVersion = "2019.4.19f1",
    Detail = "container entry in decompressed UnityFS payload",
};
var fresnel = ShaderIdentityResolver.Resolve("/cache/whatever", Read, FakeFresnel);
Check("rust-unityfs fresnel approximation", fresnel, "Fresnel",
    "rust-unityfs-family-approximation");
checks++;
if (fresnel.Detail.Contains("fresnel") && fresnel.BundleKeywords.Length == 2)
    Console.WriteLine("ok   fresnel identity in detail");
else { failures++; Console.WriteLine("FAIL fresnel detail"); }

// 16b. Every explicit approximation from the 90-bundle inventory
//      resolves through the Rust path to its stand-in shader, logged
//      as approximation. Truly unknown names still fall back.
NativeIdentity FakeNamed(string name) => new NativeIdentity
{
    Name = name,
    Container = $"assets/staging/0/standalonewindows64/abc_00000000/{name}.shader",
    Variant = "00000000",
    KeywordsPresent = Array.Empty<string>(),
    UnityVersion = "2019.4.19f1",
    Detail = "container entry in decompressed UnityFS payload",
};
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
        ShaderIdentityResolver.Resolve("/cache/whatever", Read,
            _ => FakeNamed(bundleName)),
        standIn, "rust-unityfs-family-approximation");
}
Check("rust-unityfs unknown still fallback",
    ShaderIdentityResolver.Resolve("/cache/whatever", Read,
        _ => FakeNamed("totally_unknown_thing")),
    "Fallback", "fallback", fallback: true);
// 17. Native line parsing (the C ABI contract), good and bad shapes.
checks++;
var parsed = NativeShaderIdentity.ParseLine(
    "fresnel\tassets/x/fresnel.shader\t00000040\tINSTANCING_ON,UNITY_SINGLE_PASS_STEREO\t2019.4.19f1\tdetail");
if (parsed != null && parsed.Name == "fresnel" && parsed.Variant == "00000040"
    && parsed.KeywordsPresent.Length == 2
    && NativeShaderIdentity.ParseLine("garbage") == null
    && NativeShaderIdentity.ParseLine("") == null)
    Console.WriteLine("ok   native line parse");
else { failures++; Console.WriteLine("FAIL native line parse"); }
// 18. Missing native library: TryResolve returns null, never throws.
//     (In this harness no cdylib is present unless built and copied.)
checks++;
try
{
    var missing = NativeShaderIdentity.TryResolve("/cache/does_not_exist");
    Console.WriteLine($"ok   native missing/unreadable returns {(missing == null ? "null" : "identity")}, no throw");
}
catch (Exception e) { failures++; Console.WriteLine($"FAIL native threw: {e.Message}"); }


// 19. Material keyword inference (MATERIALS.md): feature defines
//     from property presence, the resolite presence signal. This
//     is what un-whites Unlit without the patches mod.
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
    MaterialKeywordInference.Infer(shader, original,
        new HashSet<string>(textures), new HashSet<string>(values),
        cutout, outline);

// Unlit with texture + color: the white-surface fix.
CheckInfer("unlit tex+color", Infer("Unlit", "unlit",
    new[] { "_Tex" }, new[] { "_Color" }), "_COLOR", "_TEXTURE");
// Unlit with nothing set stays keyword-free (white is correct).
CheckInfer("unlit empty", Infer("Unlit", "unlit",
    Array.Empty<string>(), Array.Empty<string>()));
// Unlit cutout + mask clips; non-cutout mask multiplies.
CheckInfer("unlit cutout mask", Infer("Unlit", "unlit",
    new[] { "_Tex", "_MaskTex" }, new[] { "_Color" }, cutout: true),
    "_ALPHATEST", "_COLOR", "_MASK_TEXTURE_CLIP", "_TEXTURE");
CheckInfer("unlit mask mul", Infer("Unlit", "overlayunlit",
    new[] { "_MaskTex" }, Array.Empty<string>()), "_MASK_TEXTURE_MUL");
// PBS maps by presence; emission only from the map, never from
// _EmissionColor alone (resolite's flat-white-emission lesson).
CheckInfer("pbs maps", Infer("PBSMetallic", "pbsmetallic",
    new[] { "_MainTex", "_BumpMap", "_MetallicGlossMap", "_EmissionMap" },
    new[] { "_Color", "_Metallic" }),
    "_EMISSION", "_METALLICGLOSSMAP", "_NORMALMAP");
CheckInfer("pbs emission color alone", Infer("PBSMetallic", "pbsmetallic",
    new[] { "_MainTex" }, new[] { "_EmissionColor" }));
// Vertex-color variant hinted by the original shader name.
CheckInfer("pbs vertex color", Infer("PBSMetallic",
    "pbsvertexcolormetallic", new[] { "_MainTex" },
    Array.Empty<string>()), "_VERTEXCOLORS");
// Text defaults to MSDF; outline only when asked.
CheckInfer("text msdf", Infer("TextUnlit", "textunlit",
    new[] { "_FontAtlas" }, Array.Empty<string>()), "MSDF");
CheckInfer("ui text outline", Infer("UI_TextUnlit", "ui_textunlit",
    new[] { "_FontAtlas" }, new[] { "_OutlineSize" }, outline: true),
    "MSDF", "OUTLINE");
// UI_Unlit mask + cutout.
CheckInfer("ui unlit cutout mask", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex", "_MaskTex" }, Array.Empty<string>(),
    cutout: true), "ALPHACLIP", "_MASK_TEXTURE_CLIP");
// UIX rect clip: _Rect presence turns RECTCLIP on for UI shaders
// (material-carried case; block-carried _Rect is handled by the
// override material in MaterialManager).
CheckInfer("ui unlit rectclip", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex" }, new[] { "_Rect" }), "RECTCLIP");
CheckInfer("ui text rectclip", Infer("UI_TextUnlit", "ui_textunlit",
    new[] { "_FontAtlas" }, new[] { "_Rect" }), "MSDF", "RECTCLIP");
CheckInfer("ui unlit no rect no clip", Infer("UI_Unlit", "ui_unlit",
    new[] { "_MainTex" }, Array.Empty<string>()));
// Unknown shader infers nothing.
CheckInfer("unknown shader", Infer("Fresnel", "fresnel",
    new[] { "_Tex" }, new[] { "_Color" }));
// OriginalName survives family approximation for inference.
checks++;
var vc = ShaderIdentityResolver.Resolve("/cache/whatever", Read,
    _ => FakeNamed("pbsvertexcolormetallic"));
if (vc.ShaderName == "PBSMetallic" && vc.OriginalName == "pbsvertexcolormetallic")
    Console.WriteLine("ok   original name kept through approximation");
else { failures++; Console.WriteLine($"FAIL original name: {vc.ShaderName} / {vc.OriginalName}"); }

Console.WriteLine($"{checks} checks, {failures} failures");
return failures == 0 ? 0 : 1;
