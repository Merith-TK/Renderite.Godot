shader_type spatial;
// Port of TestShader.shader ("Unlit/TestShader", Shader Forge): a flat unlit color
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"

uniform vec4 _Color : source_color = vec4(0.5, 0.5, 0.5, 1.0);

void fragment()
{
    ALBEDO = _Color.rgb;
}
