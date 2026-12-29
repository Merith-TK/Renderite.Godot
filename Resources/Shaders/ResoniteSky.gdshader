shader_type sky;

// ResoniteSky: APPROXIMATION sky shader fed by SkyboxManager.
// One _PanoramaTex sampler, fed from host _MainTex/_Tex in C#;
// missing panorama renders the tint gradient, never magenta.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

uniform sampler2D _PanoramaTex : source_color, filter_linear, repeat_enable, hint_default_white;
uniform vec4 _Color : source_color = vec4(1.0);
uniform vec4 _SkyTint : source_color = vec4(0.35, 0.5, 0.75, 1.0);
uniform vec4 _GroundColor : source_color = vec4(0.25, 0.22, 0.2, 1.0);
uniform float _Exposure = 1.0;
uniform float _HasPanorama = 0.0;

void sky() {
	vec3 dir = EYEDIR;
	if (_HasPanorama > 0.5) {
		vec2 eq_uv = vec2(
			atan(dir.x, -dir.z) / TAU + 0.5,
			acos(clamp(dir.y, -1.0, 1.0)) / PI);
		vec4 col = texture(_PanoramaTex, eq_uv) * _Color;
		COLOR = col.rgb * _Exposure;
	} else {
		float horizon = smoothstep(-0.08, 0.25, dir.y);
		vec3 sky = mix(_GroundColor.rgb, _SkyTint.rgb, horizon);
		sky += vec3(0.12) * (1.0 - abs(dir.y));
		COLOR = sky * _Color.rgb * _Exposure;
	}
}
