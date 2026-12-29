// MaterialKeywordInference.cs
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See MATERIALS.md for the audit this implements.
//
// What this file owns:
//   Inferring shader feature keywords from the material property
//   stream the host already sends, instead of from the patches mod.
//
// Why: the hand-ported .gdshader library gates real work behind
// Unity-style keywords. Unlit.gdshader only samples its texture
// under _TEXTURE and only applies _Color under _COLOR; without
// either define it renders vec4(1.0) — flat white — no matter what
// texture and color the host set. The patches mod used to supply
// those keywords in ShaderUpload.file. Unpatched, nothing does, so
// every Unlit surface was white and PBS surfaces lost their normal,
// metallic-gloss, emission and parallax maps the same way.
//
// The port from resolite (Zach's direction, 2026-12-28): resolite
// translates Resonite material records to StandardMaterial3D and
// decides features from which fields are present in the record —
// a normal texture present means normal mapping on, an emissive
// map present means emission on, and so on. The same presence
// signal exists here in the property stream: if the host sets a
// non-null _BumpMap texture, the material has a normal map, whether
// or not a keyword ever arrives. This file is that mapping table.
//
// Deliberately dependency-free (System.* only, no Godot, no
// Renderite.Shared) so the standalone harness in
// Tests/ShaderIdentityResolverCheck can test it without Resonite.
//
// Honest limits: presence cannot distinguish every keyword pair.
// Mask textures could be multiply or clip; render type (cutout or
// not) is the tiebreaker used here. Emission is inferred only from
// an emission MAP, never from _EmissionColor alone — resolite
// learned that one the hard way: the color is often white while
// the map is black, and color-only emission washes the surface
// flat white. Vertex-color variants are inferred from the
// original (unported) shader name, since nothing in the property
// stream says the mesh carries colors.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Renderite.Godot.Source;

public static class MaterialKeywordInference
{
    /// <summary>
    /// Infer feature defines for one material.
    /// shaderName: library shader actually in use, e.g. "Unlit".
    /// originalName: name the host's shader had before family
    /// approximation, e.g. "pbsvertexcolormetallic"; may be null.
    /// texturesPresent: property names set to a non-null texture.
    /// valuesPresent: property names set to a float/vector/matrix.
    /// cutout: material render type is TransparentCutout.
    /// outline: outline size or outline color alpha is non-zero
    /// (text shaders only).
    /// Returns sorted, de-duplicated define names (no "#define").
    /// </summary>
    public static string[] Infer(
        string shaderName,
        string originalName,
        ICollection<string> texturesPresent,
        ICollection<string> valuesPresent,
        bool cutout,
        bool outline)
    {
        var defines = new HashSet<string>();
        var textures = texturesPresent ?? Array.Empty<string>();
        var values = valuesPresent ?? Array.Empty<string>();
        bool HasTex(string name) => textures.Contains(name);
        bool HasVal(string name) => values.Contains(name);
        var original = (originalName ?? "").ToLowerInvariant();
        var vertexColored = original.Contains("vertexcolor");

        switch (shaderName)
        {
            case "Unlit":
                // Unlit.gdshader: texture and color are both gated.
                // Without these two defines the shader is white.
                if (HasTex("_Tex")) defines.Add("_TEXTURE");
                if (HasVal("_Color")) defines.Add("_COLOR");
                if (HasTex("_OffsetTex")) defines.Add("_OFFSET_TEXTURE");
                if (HasTex("_MaskTex"))
                    defines.Add(cutout ? "_MASK_TEXTURE_CLIP" : "_MASK_TEXTURE_MUL");
                if (cutout) defines.Add("_ALPHATEST");
                if (vertexColored) defines.Add("_VERTEXCOLORS");
                break;

            case "UI_Unlit":
                // UI_Unlit samples MainTex unconditionally; only the
                // mask and alpha-clip paths are gated.
                if (HasTex("_MaskTex"))
                    defines.Add(cutout ? "_MASK_TEXTURE_CLIP" : "_MASK_TEXTURE_MUL");
                if (cutout) defines.Add("ALPHACLIP");
                // UIX rect clipping: DoRectClip is a no-op unless
                // RECTCLIP is defined, so elements spilled outside
                // their canvas clip rect. The host sets _Rect (on
                // the material or, usually, a per-renderer property
                // block) exactly when clipping applies, so presence
                // is the signal. See MATERIALS.md.
                if (HasVal("_Rect")) defines.Add("RECTCLIP");
                break;

            case "PBSMetallic":
            case "PBSDualSided":
                // Albedo samples unconditionally; every other map is
                // gated. Presence of the map is the signal, exactly
                // as in resolite's record translation.
                if (HasTex("_BumpMap")) defines.Add("_NORMALMAP");
                if (HasTex("_MetallicGlossMap")) defines.Add("_METALLICGLOSSMAP");
                if (HasTex("_EmissionMap")) defines.Add("_EMISSION");
                if (HasTex("_ParallaxMap")) defines.Add("_PARALLAXMAP");
                if (HasTex("_DetailAlbedoMap")) defines.Add("_DETAIL_MULX2");
                if (vertexColored) defines.Add("_VERTEXCOLORS");
                break;

            case "TextUnlit":
            case "UI_TextUnlit":
                // Without MSDF/SDF/RASTER these shaders never write
                // ALBEDO from the atlas (TextUnlit writes nothing at
                // all). Resonite text atlases are MSDF; that is the
                // default the mod's keywords used to confirm.
                defines.Add("MSDF");
                if (outline) defines.Add("OUTLINE");
                // UI_TextUnlit carries the same rect clip as
                // UI_Unlit; TextUnlit has no clip code, and an
                // unused define there is harmless.
                if (HasVal("_Rect")) defines.Add("RECTCLIP");
                break;

            case "UnlitDistanceLerp":
                if (cutout) defines.Add("ALPHA_TEST");
                if (vertexColored) defines.Add("VERTEXCOLORED");
                break;
        }

        return defines.OrderBy(d => d, StringComparer.Ordinal).ToArray();
    }
}
