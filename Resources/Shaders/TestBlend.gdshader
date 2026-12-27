shader_type spatial;
// Port of TestBlend.shader ("Custom/TestBlend"): a standard surface lerping two textures, alpha clipped at _CutOff
// (_Color is declared but unused)

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Lerp = 0.5;
ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(MainTex2)
STData(MainTex2)
uniform float _Glossiness = 0.5;
uniform float _Metallic = 0.0;
uniform float _CutOff = 0.5;

void fragment()
{
    vec4 c = mix(SampleSTTexture(MainTex, UV), SampleSTTexture(MainTex2, UV), _Lerp);
    clip(c.a - _CutOff);
    ALBEDO = c.rgb;
    METALLIC = _Metallic;
    ROUGHNESS = 1.0 - _Glossiness;
}
