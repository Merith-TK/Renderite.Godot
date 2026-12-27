shader_type spatial;
// Port of Nosamplers.shader ("Custom/Nosamplers"), a test of unity's shared samplers: a standard surface with albedo,
// metallic/smoothness from _MetallicMap (r, a), and emission averaging two maps. _Albedo1 - 3 are declared but unused

#define PBS_LIT
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
ColorTexture2DWhite(Albedo)
STData(Albedo)
MapTexture2DOne(MetallicMap)
ColorTexture2DWhite(EmissionMap)
ColorTexture2DWhite(EmissionMap1)
uniform float _Glossiness = 0.5;
uniform float _Metallic = 0.0;

void fragment()
{
    // unity's uv_Albedo, everything is sampled with the albedo's tiling
    vec2 uv = UV * _Albedo_ST.xy + _Albedo_ST.zw;
    vec4 c = SampleTexture(Albedo, uv) * _Color;
    vec4 m = SampleTexture(MetallicMap, uv);
    EMISSION = mix(SampleTexture(EmissionMap, uv).rgb, SampleTexture(EmissionMap1, uv).rgb, 0.5);
    PBSLighting l = PBSResolveLighting(c.rgb, vec4(m.r, 0.0, 0.0, m.a));
    PBSApplyLighting(l);
}
