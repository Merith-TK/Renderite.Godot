shader_type spatial;

// Port of PBSColorMask.shader
// the unity shader checks this keyword without declaring it, so it never has an effect there
#ifdef _MULTI_VALUES
#undef _MULTI_VALUES
#endif
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

MapTexture2DZero(ColorMask)
STData(ColorMask)

uniform vec4 _Color1 : source_color = vec4(0.0, 1.0, 0.0, 1.0);
uniform vec4 _Color2 : source_color = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 _Color3 : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform vec4 _EmissionColor1 : source_color = vec4(0.0);
uniform vec4 _EmissionColor2 : source_color = vec4(0.0);
uniform vec4 _EmissionColor3 : source_color = vec4(0.0);

void fragment()
{
    ApplyDepthOffset
    vec2 uv = PBSMainUV(UV);
    vec4 mask = SampleSTTexture(ColorMask, UV);
    float weight = clamp(1.0 / (mask.r + mask.g + mask.b + mask.a), 0.0, 1.0);

    PBSSurface s;
    s.color = (_Color * mask.r + _Color1 * mask.g + _Color2 * mask.b + _Color3 * mask.a) * weight;
    #ifdef _ALBEDOTEX
    s.color *= SampleTexture(MainTex, uv);
    #endif

    s.normal = PBSNormal(uv);
    s.occlusion = PBSOcclusion(uv);

    s.surface = PBSSurfaceParams(uv);
    #if defined(_METALLICMAP) && defined(_MULTI_VALUES)
        s.surface.r *= _Metallic;
        s.surface.a *= _Glossiness;
    #endif

    vec4 emission = (_EmissionColor * mask.r + _EmissionColor1 * mask.g + _EmissionColor2 * mask.b + _EmissionColor3 * mask.a) * weight;
    #ifdef _EMISSIONTEX
    emission *= SampleTexture(EmissionMap, uv);
    #endif
    s.emission = emission.rgb;

    PBSApplySurface(s);
}
