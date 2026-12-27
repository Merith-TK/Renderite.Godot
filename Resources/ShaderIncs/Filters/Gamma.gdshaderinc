// Port of Filters/Gamma.shader (and Gamma_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"

uniform float _Gamma = 2.2;

void vertex()
{
    FilterVertex
}

void fragment()
{
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    c.rgb = pow(c.rgb, vec3(_Gamma));
    FilterOutput(c)
}
