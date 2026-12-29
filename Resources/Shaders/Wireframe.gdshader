shader_type spatial;

// Wireframe.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// Resonite's wireframe / wireframedoublesided shaders draw mesh
// edges. Godot has a native wireframe render mode, so this is the
// honest cheap version: unshaded edges tinted by _Color, double
// sided for both (the single-sided variant loses its culling).
// Note: wireframe render mode works in Forward+/Mobile; the
// Compatibility renderer also needs
// RenderingServer.set_debug_generate_wireframes(true) before mesh
// load, otherwise this draws solid (verified in a scratch project).

render_mode unshaded, wireframe, cull_disabled;

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	ALBEDO = _Color.rgb;
	ALPHA = _Color.a;
}
