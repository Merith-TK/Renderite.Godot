shader_type spatial;

// Reflection.gdshader — APPROXIMATION, not a port.
// AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
// direction, 2026-12-28, for the no-mod shader identity experiment.
// See SHADER_IDENTITY.md (inventory section).
//
// Resonite's reflection shader shows an environment reflection,
// usually from a cubemap the host provides. There is no cubemap
// property verified here, so this leans on Godot's own environment
// lighting: fully metallic, low roughness, tinted by _Color. It
// reflects the scene sky/probes, not the host's cubemap.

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
