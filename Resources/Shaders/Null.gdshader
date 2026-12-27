shader_type spatial;
render_mode unshaded;

// Port of Common/Null.shader: a dark 3D checkerboard in object space

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

varying vec3 checker;

const float TRANSITION = 50.0;

void transition(float p, inout float a, inout float b)
{
    p *= TRANSITION;

    if (p < TRANSITION * 0.25) p = saturate(p + 0.5);
    else if (p < TRANSITION * 0.75) p = 1.0 - saturate(p - TRANSITION * 0.5 - 0.5);
    else p = 1.0 - saturate(TRANSITION - p + 0.5);

    float oldA = a;
    a = mix(a, b, p);
    b = mix(b, oldA, p);
}

void vertex()
{
    checker = UnitySpace(VERTEX) * 5.0;
}

void fragment()
{
    // Offset 2,2 in unity, for every material
    WriteDepthWithOffset(2.0, 2.0)

    vec3 c = fract(checker);
    float a = 0.0;
    float b = 0.05;

    transition(c.x, a, b);
    transition(c.y, a, b);
    transition(c.z, a, b);

    ALBEDO = vec3(a);
}
