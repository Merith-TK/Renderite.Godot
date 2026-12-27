// Port of Filters/HSV.shader (and HSV_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _HSVOffset = vec4(0.2, 0.2, 0.2, 0.0);
uniform vec4 _HSVMul = vec4(1.0, 1.0, 1.0, 1.0);

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    vec3 rgb = c.rgb;
    vec3 hsv = RGB_To_HSV_NoClip(rgb);
    hsv *= _HSVMul.xyz;
    hsv += _HSVOffset.xyz;
    hsv.x = fract(hsv.x);
    hsv.y = saturate(hsv.y);
    c.rgb = HSV_To_RGB(hsv);
    FilterOutput(c)
}
