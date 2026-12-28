shader_type spatial;
// Port of ToonShading/ToonStandard.shader, see ResoniteToon.gdshaderinc

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
// the surface always sets a normal map
#define PBS_USE_NORMAL_MAP
#define PBS_TOON_REFLECTION
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteToon.gdshaderinc"

uniform float _Mode = 0.0;
uniform float _Cutoff = 0.5;
uniform vec4 _Color : source_color = vec4(1.0);
ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2DOne(SpecGlossMap)
uniform vec4 _SpecColor : source_color = vec4(0.0);
uniform float _Glossiness = 0.5;
NormalTexture2D(BumpMap)
uniform float _BumpScale = 1.0;
ColorTexture2DWhite(EmissionMap)
// HDR properties are linear in unity
uniform vec4 _EmissionColor = vec4(0.0);

void fragment()
{
    vec2 uv = UV * _MainTex_ST.xy + _MainTex_ST.zw;

    vec4 c = SampleTexture(MainTex, uv) * _Color;
    vec4 specGloss = SampleTexture(SpecGlossMap, uv);
    vec3 normal = UnpackScaleNormal(SampleTexture(BumpMap, uv), _BumpScale);

    ToonSetSurface(c.rgb, specGloss.rgb * _SpecColor.rgb, specGloss.a * _Glossiness, normal)
    EMISSION = SampleTexture(EmissionMap, uv).rgb * _EmissionColor.rgb + ToonFresnel(toonDiffuse, VIEW, pbsNormal);
}
