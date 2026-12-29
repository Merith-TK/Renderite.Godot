// MaterialKeywordInference: feature defines from property presence.
// The ported shaders gate sampling behind Unity keywords the patches
// mod used to supply; unpatched, presence in the property stream is
// the signal (resolite's record-translation rule). Limits in docs.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Renderite.Godot.Source;

public static class MaterialKeywordInference
{
    /// <summary>Infer feature defines for one material, sorted and
    /// de-duplicated (no "#define" prefix).</summary>
    public static string[] Infer(ShaderIdentity identity, MaterialPresence presence)
    {
        var defines = new HashSet<string>();
        bool HasTex(string name) => presence.HasTexture(name);
        bool HasVal(string name) => presence.HasValue(name);

        switch (identity.Name)
        {
            case "Unlit":
                // Texture and color are both gated; without these
                // two defines the shader renders flat white.
                if (HasTex("_Tex")) defines.Add("_TEXTURE");
                if (HasVal("_Color")) defines.Add("_COLOR");
                if (HasTex("_OffsetTex")) defines.Add("_OFFSET_TEXTURE");
                if (HasTex("_MaskTex"))
                    defines.Add(presence.Cutout ? "_MASK_TEXTURE_CLIP" : "_MASK_TEXTURE_MUL");
                if (presence.Cutout) defines.Add("_ALPHATEST");
                if (identity.VertexColored) defines.Add("_VERTEXCOLORS");
                break;

            case "UI_Unlit":
                // Samples MainTex unconditionally; mask, alpha-clip
                // and rect-clip paths are gated. _Rect presence is
                // the clip signal (material- or block-carried).
                if (HasTex("_MaskTex"))
                    defines.Add(presence.Cutout ? "_MASK_TEXTURE_CLIP" : "_MASK_TEXTURE_MUL");
                if (presence.Cutout) defines.Add("ALPHACLIP");
                if (HasVal("_Rect")) defines.Add("RECTCLIP");
                break;

            case "PBSMetallic":
            case "PBSDualSided":
                // Albedo samples unconditionally; every other map is
                // gated. Emission only from the map, never from
                // _EmissionColor alone (resolite's flat-white lesson:
                // the color is often white while the map is black).
                if (HasTex("_BumpMap")) defines.Add("_NORMALMAP");
                if (HasTex("_MetallicGlossMap")) defines.Add("_METALLICGLOSSMAP");
                if (HasTex("_EmissionMap")) defines.Add("_EMISSION");
                if (HasTex("_ParallaxMap")) defines.Add("_PARALLAXMAP");
                if (HasTex("_DetailAlbedoMap")) defines.Add("_DETAIL_MULX2");
                if (identity.VertexColored) defines.Add("_VERTEXCOLORS");
                break;

            case "TextUnlit":
            case "UI_TextUnlit":
                // Without MSDF/SDF/RASTER the atlas is never decoded.
                // Resonite text atlases are MSDF.
                defines.Add("MSDF");
                if (presence.Outline) defines.Add("OUTLINE");
                if (HasVal("_Rect")) defines.Add("RECTCLIP");
                break;

            case "UnlitDistanceLerp":
                if (presence.Cutout) defines.Add("ALPHA_TEST");
                if (identity.VertexColored) defines.Add("VERTEXCOLORED");
                break;
        }

        return defines.OrderBy(d => d, StringComparer.Ordinal).ToArray();
    }
}
