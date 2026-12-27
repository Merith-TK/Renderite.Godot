// Port of Filters/Invert.shader (and Invert_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"

uniform float _Lerp = 1.0;

void vertex()
{
    FilterVertex
}

void fragment()
{
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    c.rgb = mix(c.rgb, 1.0 - c.rgb, _Lerp);
    FilterOutput(c)
}
