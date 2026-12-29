shader_type spatial;

// Projection360: APPROXIMATION, not a port.
// Equirect panorama by world view direction. Texture property
// unverified as a material; _MainTex chosen, may need _Tex.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded, cull_disabled, depth_draw_opaque;

ColorTexture2DWhite(MainTex)

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	vec3 dir = normalize(mat3(INV_VIEW_MATRIX) * VERTEX);
	vec2 eq_uv = vec2(
		atan(dir.x, -dir.z) / TAU + 0.5,
		acos(clamp(dir.y, -1.0, 1.0)) / PI);
	vec4 col = SampleTexture(MainTex, eq_uv) * _Color;
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
