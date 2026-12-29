shader_type spatial;

// Fresnel: APPROXIMATION (fresnel/overlayfresnel), not a port.
// Rim glow from view angle; property names beyond _Color guessed.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

render_mode unshaded;

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _FresnelPower = 2.0;
uniform float _FresnelScale = 1.0;

void fragment() {
	float ndv = clamp(dot(normalize(NORMAL), normalize(VIEW)), 0.0, 1.0);
	float rim = pow(1.0 - ndv, max(_FresnelPower, 0.01)) * _FresnelScale;
	vec4 col = _Color;
	col.rgb *= rim;
	col.a *= clamp(rim, 0.0, 1.0);
	ALBEDO = col.rgb;
	SetAlpha(col.a);
}
