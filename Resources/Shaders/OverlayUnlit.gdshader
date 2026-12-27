shader_type spatial;
render_mode unshaded;

// Port of Common/OverlayUnlit.shader
// unlit, with separate inputs for the parts that are behind other geometry (see ResoniteOverlay.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteOverlay.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(BehindTex)
STData(BehindTex)
ColorTexture2DWhite(FrontTex)
STData(FrontTex)

uniform vec4 _BehindColor : source_color = vec4(0.5);
uniform vec4 _FrontColor : source_color = vec4(1.0);
uniform float _Cutoff = 0.5;
uniform float _PolarPow = 1.0;

void fragment()
{
    ApplyDepthOffset
    // inputs for both sides are always sampled and then selected, so texture derivatives stay valid along the edge
    bool behind = OverlayIsBehind;

    #ifdef _TEXTURE
    #ifdef _POLARUV
    vec2 polarUv = PolarUV(UV * 2.0 - 1.0, _PolarPow);
    vec4 col = mix(SamplePolarSTTexture(FrontTex, polarUv), SamplePolarSTTexture(BehindTex, polarUv), float(behind));
    #else
    vec4 col = mix(SampleSTTexture(FrontTex, UV), SampleSTTexture(BehindTex, UV), float(behind));
    #endif
    col *= behind ? _BehindColor : _FrontColor;
    #else
    vec4 col = behind ? _BehindColor : _FrontColor;
    #endif

    #ifdef _ALPHATEST
    if (col.a < _Cutoff) { discard; }
    #endif

    EVR_APPLY_VERTEX_COLORS_FRAG(col);

    #ifdef _MUL_RGB_BY_ALPHA
    col.rgb *= col.a;
    #endif

    #ifdef _MUL_ALPHA_INTENSITY
    float mulfactor = (col.r + col.g + col.b) * 0.3333333;
    col.a *= mulfactor;
    #endif

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
