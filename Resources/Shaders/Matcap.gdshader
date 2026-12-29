shader_type spatial;

// Matcap: APPROXIMATION, EXPERIMENTAL (probation).
// View-normal texture sample. Texture property unverified;
// _MainTex chosen (skybox-verified name), may need _Tex.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded;

ColorTexture2DWhite(MainTex)

uniform vec4 _Color : source_color = vec4(1.0);

void fragment() {
	vec3 n = normalize(NORMAL);
	vec2 matcap_uv = n.xy * 0.5 + 0.5;
	vec4 col = SampleTexture(MainTex, matcap_uv) * _Color;
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
