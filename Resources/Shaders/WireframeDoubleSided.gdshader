shader_type spatial;
render_mode unshaded, cull_disabled;

// Port of Common/WireframeDoubleSided.shader (see ResoniteWireframe.gdshaderinc for how the geometry shader is replaced)
// unity draws the back faces (inner colors) before the front faces, in separate passes
// RENDERITE_PASSES _WireframePass 0 1
#define DEFAULT_ZWRITE_MODE 1
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteWireframe.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)

uniform vec4 _LineColor : source_color = vec4(1.0);
uniform vec4 _FillColor : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _LineFarColor : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _FillFarColor : source_color = vec4(0.0, 0.0, 0.0, 0.0);
uniform vec4 _InnerLineColor : source_color = vec4(1.0);
uniform vec4 _InnerFillColor : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _InnerLineFarColor : source_color = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _InnerFillFarColor : source_color = vec4(0.0, 0.0, 0.0, 0.0);

uniform float _Exp = 1.0;

uniform float _WireframePass = 0.0;

void vertex()
{
    WireframeVertex
}

void fragment()
{
    ApplyDepthOffset
    if (FRONT_FACING != (_WireframePass > 0.5)) discard;

    vec3 worldPos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float l = WireframeLineLerp(WireframeDistances(worldPos));

    vec4 fillColor;
    vec4 lineColor;
    if (FRONT_FACING)
    {
        #ifdef _FRESNEL
        float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), _Exp);
        fillColor = mix(_FillColor, _FillFarColor, fresnel);
        lineColor = mix(_LineColor, _LineFarColor, fresnel);
        #else
        fillColor = _FillColor;
        lineColor = _LineColor;
        #endif
    }
    else
    {
        #ifdef _FRESNEL
        float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), _Exp);
        fillColor = mix(_InnerFillColor, _InnerFillFarColor, fresnel);
        lineColor = mix(_InnerLineColor, _InnerLineFarColor, fresnel);
        #else
        fillColor = _InnerFillColor;
        lineColor = _InnerLineColor;
        #endif
    }

    vec4 c = mix(fillColor, lineColor, l) * SampleSTTexture(MainTex, UV);
    ALBEDO = c.rgb;
    ALPHA = c.a;
}
