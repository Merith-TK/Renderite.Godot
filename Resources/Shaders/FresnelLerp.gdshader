shader_type spatial;
render_mode unshaded;

// Port of Common/FresnelLerp.shader
// Fresnel with two sets of colors/textures/exponents, blended by _Lerp or a lerp texture
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

MapTexture2DZero(LerpTex)
STData(LerpTex)
ColorTexture2DWhite(FarTex0)
STData(FarTex0)
ColorTexture2DWhite(FarTex1)
STData(FarTex1)
ColorTexture2DWhite(NearTex0)
STData(NearTex0)
ColorTexture2DWhite(NearTex1)
STData(NearTex1)
MapTexture2D(NormalMap0)
STData(NormalMap0)
MapTexture2D(NormalMap1)
STData(NormalMap1)

uniform float _Lerp = 0.0;
uniform float _Exp0 = 1.0;
uniform float _Exp1 = 1.0;
uniform float _GammaCurve = 2.2;
uniform vec4 _FarColor0 : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _NearColor0 : source_color = vec4(1.0);
uniform vec4 _FarColor1 : source_color = vec4(0.2, 0.2, 0.2, 1.0);
uniform vec4 _NearColor1 : source_color = vec4(0.8);
uniform float _LerpPolarPow = 1.0;

void fragment()
{
    ApplyDepthOffset
    #if defined(_LERPTEX)
    float l = SampleSTTexture(LerpTex, UV).r;
    #ifdef _MULTI_VALUES
    l *= _Lerp;
    #endif
    #elif defined(_LERPTEX_POLARUV)
    float l = SamplePolarSTTexture(LerpTex, PolarUV(UV * 2.0 - 1.0, _LerpPolarPow)).r;
    #ifdef _MULTI_VALUES
    l *= _Lerp;
    #endif
    #else
    float l = _Lerp;
    #endif

    vec3 n = NORMAL;
    #ifdef _NORMALMAP
    vec4 packedNormal = mix(SampleSTTexture(NormalMap0, UV), SampleSTTexture(NormalMap1, UV), l);
    n = TangentToViewNormal(UnpackScaleNormal(packedNormal, 1.0));
    #endif

    float fresnel = pow(pow(1.0 - abs(dot(n, VIEW)), mix(_Exp0, _Exp1, l)), _GammaCurve);

    vec4 farColor = mix(_FarColor0, _FarColor1, l);
    vec4 nearColor = mix(_NearColor0, _NearColor1, l);

    #ifdef _TEXTURE
    farColor *= mix(SampleSTTexture(FarTex0, UV), SampleSTTexture(FarTex1, UV), l);
    nearColor *= mix(SampleSTTexture(NearTex0, UV), SampleSTTexture(NearTex1, UV), l);
    #endif

    vec4 col = mix(nearColor, farColor, fresnel);

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
