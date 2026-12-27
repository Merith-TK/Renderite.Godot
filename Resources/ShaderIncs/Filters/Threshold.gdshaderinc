// Port of Filters/Threshold.shader (and Threshold_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform float _Threshold = 0.5;
uniform float _Transition = 0.01;

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    c.rgb -= _Threshold;
    c.rgb /= _Transition;
    c.rgb += _Transition * 0.5; // sic, matches unity
    c.rgb = saturate(c.rgb);
    FilterOutput(c)
}
