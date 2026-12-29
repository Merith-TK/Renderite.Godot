shader_type spatial;

// Reflection: APPROXIMATION, EXPERIMENTAL (probation).
// Godot environment reflection (metallic, low roughness),
// not the host cubemap; no cubemap property is verified.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Glossiness = 0.9;

void fragment() {
	ALBEDO = _Color.rgb;
	METALLIC = 1.0;
	ROUGHNESS = clamp(1.0 - _Glossiness, 0.02, 1.0);
	SetAlpha(_Color.a);
}
