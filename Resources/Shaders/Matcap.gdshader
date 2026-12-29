shader_type spatial;

// Matcap.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// A matcap shader samples a texture by view-space normal direction,
// faking a lit sphere's shading. Which texture property the host
// sets is not verified, so both _MainTex and _Tex are declared and
// multiplied (unset textures default to white, so whichever one the
// host actually sets carries the image).

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded;

ColorTexture2DWhite(MainTex)
ColorTexture2DWhite(Tex)

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	vec3 n = normalize(NORMAL);
	vec2 matcap_uv = n.xy * 0.5 + 0.5;
	vec4 col = SampleTexture(MainTex, matcap_uv)
		* SampleTexture(Tex, matcap_uv) * _Color;
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
