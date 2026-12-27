shader_type spatial;
// Port of Special/Circle.shader ("Unlit/Circle"). Unity hardcodes Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, Cull Off
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

// declared by unity but unused, the circle is always white
uniform vec4 _Color : source_color = vec4(1.0);

void fragment()
{
    // despite the name, this is a diamond (L1 distance)
    float dst = dot(abs(UV - vec2(0.5)), vec2(1.0));
    float aaf = fwidth(dst);
    dst = 1.0 - smoothstep(0.2 - aaf, 0.2, dst);

    ALBEDO = vec3(1.0);
    ALPHA = dst;
}
