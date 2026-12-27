// Port of Filters/Posterize.shader (and Posterize_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"

uniform float _Levels = 10.0;

void vertex()
{
    FilterVertex
}

void fragment()
{
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    c.rgb = round(c.rgb * _Levels) / _Levels;
    FilterOutput(c)
}
