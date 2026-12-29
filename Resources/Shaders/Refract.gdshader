shader_type spatial;

// Refract.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// A refract shader offsets the screen behind the surface by its
// normal, like rough glass. This does that with a fixed strength;
// the real shader's property names and normal-map handling are not
// verified. Pattern follows the existing Blur.gdshader screen
// sampling in this library.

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
