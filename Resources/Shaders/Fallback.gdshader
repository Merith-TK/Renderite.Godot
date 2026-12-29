shader_type spatial;

// Fallback.gdshader
//
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md.
//
// Generic shader for Resonite shaders with no hand-ported .gdshader
// in this library yet, and for uploads whose identity could not be
// recovered renderer-side. Loud magenta checker: visible, obviously
// a placeholder, never invisible and never mistaken for real shading.
// _Color is declared because material updates will set it; tinting
// the checker by it keeps some scene readability.

render_mode unshaded, cull_disabled;

uniform vec4 _Color = vec4(1.0, 1.0, 1.0, 1.0);

void fragment() {
	vec2 cell = floor(UV * 8.0);
	float checker = mod(cell.x + cell.y, 2.0);
	vec3 magenta = vec3(1.0, 0.0, 1.0);
	vec3 dark = vec3(0.15, 0.0, 0.15);
	ALBEDO = mix(dark, magenta, checker) * _Color.rgb;
	ALPHA = _Color.a;
}
