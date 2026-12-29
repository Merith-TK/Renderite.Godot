shader_type spatial;

// Refract: APPROXIMATION, EXPERIMENTAL (probation).
// Screen offset by normal at fixed strength; real property
// names and normal-map handling are not verified.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded;

uniform vec4 _Color : source_color = vec4(1.0);
uniform float RefractionStrength = 0.03;
uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, filter_linear_mipmap;

void fragment() {
	vec3 n = normalize(NORMAL);
	vec2 offset = n.xy * RefractionStrength;
	vec3 behind = texture(SCREEN_TEXTURE, SCREEN_UV + offset).rgb;
	vec4 col = vec4(behind, 1.0) * _Color;
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
