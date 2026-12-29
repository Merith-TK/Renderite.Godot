shader_type sky;

// ResoniteSky.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See MATERIALS.md (skybox section).
//
// The host signals the world skybox as a material asset id on the
// active non-overlay render space (RenderSpaceUpdate.
// skyboxMaterialAssetId); the Unity renderer assigns that material
// to RenderSettings.skybox. Godot sky materials must be sky
// shaders, so the host material cannot be assigned directly.
// RendererManager copies the host material's known params into
// this shader instead: panorama texture if present, else a
// procedural gradient from the tint colors.
//
// One panorama sampler, fed from whichever of _MainTex/_Tex the
// host set (RendererManager converts the RenderingServer texture
// RID to a RenderingDevice RID; wrapping the RS RID directly
// rendered the whole sky magenta). hint_default_white plus the
// _HasPanorama gate mean a missing texture is a sane gradient,
// never magenta. filter_linear, not mipmap: host textures upload
// base level only.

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
