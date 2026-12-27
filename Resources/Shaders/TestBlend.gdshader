shader_type spatial;
// Port of TestBlend.shader ("Custom/TestBlend"): a standard surface lerping two textures, alpha clipped at _CutOff
// (_Color is declared but unused)

#define PBS_LIT
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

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
    PBSLighting l = PBSResolveLighting(c.rgb, vec4(_Metallic, 0.0, 0.0, _Glossiness));
    PBSApplyLighting(l);
}
