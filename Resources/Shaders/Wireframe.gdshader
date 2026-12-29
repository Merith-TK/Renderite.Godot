shader_type spatial;

// Wireframe: APPROXIMATION, EXPERIMENTAL (probation).
// Godot wireframe render mode, double-sided for both variants;
// Compatibility also needs debug wireframe generation, else solid.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

render_mode unshaded, wireframe, cull_disabled;

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	ALBEDO = _Color.rgb;
	ALPHA = _Color.a;
}
