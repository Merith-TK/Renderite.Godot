shader_type spatial;

// Fallback: magenta checker for unknown/unrecoverable shaders.
// Loud placeholder, never invisible. _Color tints the checker.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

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
