shader_type spatial;
// Port of NewUnlitShader.shader ("Unlit/NewUnlitShader", Shader Forge). Despite the name it's lambert lit: unity's flat ambient color (black in Resonite) plus
// N.L diffuse from every light, no specular, which is godot's diffuse with the specular and reflections turned off

render_mode ambient_light_disabled;

uniform vec4 _node_2829 : source_color = vec4(0.5, 0.5, 0.5, 1.0);

void fragment()
{
    ALBEDO = _node_2829.rgb;
    METALLIC = 0.0;
    ROUGHNESS = 1.0;
    SPECULAR = 0.0;
}
