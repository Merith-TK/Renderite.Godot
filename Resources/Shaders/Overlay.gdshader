shader_type spatial;
// Port of Overlay.shader ("Unlit/Overlay", made with Shader Forge): a texture tinted by _Blend, drawn on top of everything.
// Unity hardcodes Blend SrcAlpha OneMinusSrcAlpha, ZTest Always, ZWrite Off and the Overlay queue
render_mode unshaded, blend_mix, depth_test_disabled, depth_draw_never;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

ColorTexture2DWhite(MainTexture)
STData(MainTexture)
uniform vec4 _Blend : source_color = vec4(1.0);
// declared by unity but unused
uniform float _Cutoff = 0.5;

void fragment()
{
    vec4 tex = SampleSTTexture(MainTexture, UV);
    ALBEDO = tex.rgb * _Blend.rgb;
    ALPHA = _Blend.a * tex.a;
}
