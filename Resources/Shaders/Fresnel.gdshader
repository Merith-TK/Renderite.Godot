shader_type spatial;

// Fresnel.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// Resonite's fresnel / overlayfresnel shaders are rim-glow effects:
// brightness rises as the view direction grazes the surface. This
// reproduces that behavior from the name and standard fresnel math
// only; property names beyond _Color are guesses and may not match
// what the host sets, in which case defaults carry the look.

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
