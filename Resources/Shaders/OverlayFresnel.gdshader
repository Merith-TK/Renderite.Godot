shader_type spatial;
render_mode unshaded;

// Port of Common/OverlayFresnel.shader
// fresnel, with separate inputs for the parts that are behind other geometry (see ResoniteOverlay.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteOverlay.gdshaderinc"

ColorTexture2DWhite(BehindFarTex)
STData(BehindFarTex)
ColorTexture2DWhite(BehindNearTex)
STData(BehindNearTex)
ColorTexture2DWhite(FrontFarTex)
STData(FrontFarTex)
ColorTexture2DWhite(FrontNearTex)
STData(FrontNearTex)
MapTexture2D(NormalMap)
STData(NormalMap)

uniform float _Exp = 1.0;
uniform float _GammaCurve = 2.2;
uniform vec4 _BehindFarColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _BehindNearColor : source_color = vec4(1.0);
uniform vec4 _FrontFarColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _FrontNearColor : source_color = vec4(1.0);
uniform float _PolarPow = 1.0;
uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

void fragment()
{
    // inputs for both sides are always sampled and then selected, so texture derivatives stay valid along the edge
    bool behind = OverlayIsBehind;

    vec3 n = NORMAL;
    #ifdef _NORMALMAP
    n = TangentToViewNormal(UnpackScaleNormal(SampleSTTexture(NormalMap, UV), 1.0));
    #endif

    float fresnel = pow(1.0 - abs(dot(n, VIEW)), _Exp);
    // unity only applies the gamma curve in the front pass
    if (!behind) fresnel = pow(fresnel, _GammaCurve);

    vec4 farColor = behind ? _BehindFarColor : _FrontFarColor;
    vec4 nearColor = behind ? _BehindNearColor : _FrontNearColor;

    #ifdef _TEXTURE
    #ifdef _POLARUV
    vec2 polarUv = PolarUV(UV * 2.0 - 1.0, _PolarPow);
    farColor *= mix(SamplePolarSTTexture(FrontFarTex, polarUv), SamplePolarSTTexture(BehindFarTex, polarUv), float(behind));
    nearColor *= mix(SamplePolarSTTexture(FrontNearTex, polarUv), SamplePolarSTTexture(BehindNearTex, polarUv), float(behind));
    #else
    farColor *= mix(SampleSTTexture(FrontFarTex, UV), SampleSTTexture(BehindFarTex, UV), float(behind));
    nearColor *= mix(SampleSTTexture(FrontNearTex, UV), SampleSTTexture(BehindNearTex, UV), float(behind));
    #endif
    #endif

    vec4 col = mix(nearColor, farColor, fresnel);

    // unity only does this in the behind pass
    #ifdef _MUL_ALPHA_INTENSITY
    if (behind)
    {
        float mulfactor = (col.r + col.g + col.b) * 0.3333333;
        col.a *= mulfactor * mulfactor;
    }
    #endif

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
