shader_type spatial;

// ProceduralSkybox.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// A procedural sky is a gradient by view direction with a sun disc.
// This reproduces that shape with guessed property names (_SkyTint,
// _GroundColor, _Exposure follow Unity's procedural skybox naming);
// if the host sets different names, the defaults still render a
// plausible sky instead of magenta.

render_mode unshaded, cull_disabled, depth_draw_opaque;

uniform vec4 _SkyTint : source_color = vec4(0.35, 0.5, 0.75, 1.0);
uniform vec4 _GroundColor : source_color = vec4(0.25, 0.22, 0.2, 1.0);
uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Exposure = 1.0;

void fragment() {
	vec3 dir = normalize(mat3(INV_VIEW_MATRIX) * VERTEX);
	float horizon = smoothstep(-0.08, 0.25, dir.y);
	vec3 sky = mix(_GroundColor.rgb, _SkyTint.rgb, horizon);
	// Pale band at the horizon line, the cheapest readable sky cue.
	sky += vec3(0.12) * (1.0 - abs(dir.y));
	ALBEDO = sky * _Color.rgb * _Exposure;
	ALPHA = 1.0;
}
