shader_type spatial;

// Projection360.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// Resonite's projection360 shows an equirectangular panorama,
// usually on a sky sphere. This samples the texture by world-space
// view direction converted to equirect UV, so it reads as a
// panorama regardless of mesh UVs. Texture property name is not
// verified: _MainTex and _Tex are both declared and multiplied
// (unset defaults to white). Rotation/offset properties the real
// shader may have are not reproduced.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded, cull_disabled, depth_draw_opaque;

ColorTexture2DWhite(MainTex)
ColorTexture2DWhite(Tex)

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	vec3 dir = normalize(mat3(INV_VIEW_MATRIX) * VERTEX);
	vec2 eq_uv = vec2(
		atan(dir.x, -dir.z) / TAU + 0.5,
		acos(clamp(dir.y, -1.0, 1.0)) / PI);
	vec4 col = SampleTexture(MainTex, eq_uv)
		* SampleTexture(Tex, eq_uv) * _Color;
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
