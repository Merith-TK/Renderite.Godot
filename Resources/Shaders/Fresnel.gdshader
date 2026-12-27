shader_type spatial;
render_mode unshaded;

// Port of Common/Fresnel.shader
// blends between a near and far color/texture based on the view angle
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(FarTex)
STData(FarTex)
ColorTexture2DWhite(NearTex)
STData(NearTex)
MapTexture2D(NormalMap)
STData(NormalMap)
MapTexture2DOne(MaskTex)
STData(MaskTex)

uniform float _Exp = 1.0;
uniform float _GammaCurve = 1.0;
uniform vec4 _FarColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _NearColor : source_color = vec4(1.0);
uniform float _NormalScale = 1.0;
uniform float _Cutoff = 0.5;
uniform float _PolarPow = 1.0;

void fragment()
{
    ApplyDepthOffset
    vec3 n = NORMAL;
    #ifdef _NORMALMAP
    n = TangentToViewNormal(UnpackScaleNormal(SampleSTTexture(NormalMap, UV), _NormalScale));
    #endif

    float fresnel = pow(1.0 - abs(dot(n, VIEW)), _Exp);

    vec4 farColor = _FarColor;
    vec4 nearColor = _NearColor;

    #ifdef _TEXTURE
    #ifdef _POLARUV
    vec2 polarUv = PolarUV(UV * 2.0 - 1.0, _PolarPow);
    farColor *= SamplePolarSTTexture(FarTex, polarUv);
    nearColor *= SamplePolarSTTexture(NearTex, polarUv);
    #else
    farColor *= SampleSTTexture(FarTex, UV);
    nearColor *= SampleSTTexture(NearTex, UV);
    #endif
    #endif

    fresnel = pow(fresnel, _GammaCurve);
    vec4 col = mix(nearColor, farColor, fresnel);

    #if defined(_MASK_TEXTURE_MUL) || defined(_MASK_TEXTURE_CLIP)
    vec4 mask = SampleSTTexture(MaskTex, UV);
    float mul = (mask.r + mask.g + mask.b) * 0.3333333 * mask.a;
    #ifdef _MASK_TEXTURE_MUL
    col.a *= mul;
    #endif
    #ifdef _MASK_TEXTURE_CLIP
    if (mul - _Cutoff <= 0.0) { discard; }
    #endif
    #endif

    #if defined(_ALPHATEST) && !defined(_MASK_TEXTURE_CLIP)
    if (col.a < _Cutoff) { discard; }
    #endif

    EVR_APPLY_VERTEX_COLORS_FRAG(col);

    #ifdef _MUL_ALPHA_INTENSITY
    float mulfactor = (col.r + col.g + col.b) * 0.3333333;
    col.a *= mulfactor * mulfactor;
    #endif

    // EVR_APPLY_ALPHA_OUTPUT
    col.a = pow(col.a, _GammaCurve);

    ALBEDO = col.rgb;
    SetAlpha(col.a);
    SetAlphaCutout(_Cutoff);
}
