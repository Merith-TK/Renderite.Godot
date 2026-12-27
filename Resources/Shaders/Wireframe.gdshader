shader_type spatial;
render_mode unshaded;

// Port of Common/Wireframe.shader (see ResoniteWireframe.gdshaderinc for how the geometry shader is replaced)
// alpha blended, unity: Blend SrcAlpha OneMinusSrcAlpha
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

uniform float _Exp = 1.0;

void vertex()
{
    WireframeVertex
}

void fragment()
{
    ApplyDepthOffset
    vec3 worldPos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float l = WireframeLineLerp(WireframeDistances(worldPos));

    #ifdef _FRESNEL
    float fresnel = pow(1.0 - abs(dot(NORMAL, VIEW)), _Exp);
    vec4 fillColor = mix(_FillColor, _FillFarColor, fresnel);
    vec4 lineColor = mix(_LineColor, _LineFarColor, fresnel);
    #else
    vec4 fillColor = _FillColor;
    vec4 lineColor = _LineColor;
    #endif

    vec4 c = mix(fillColor, lineColor, l) * SampleSTTexture(MainTex, UV);
    ALBEDO = c.rgb;
    ALPHA = c.a;
}
