// Unity's built in "VertexLit" shader, which several shaders fall back to. Lit per pixel instead of per vertex
#ifndef RESONITE_VERTEX_LIT
#define RESONITE_VERTEX_LIT

render_mode ambient_light_disabled, shadows_disabled;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
uniform vec4 _SpecColor : source_color = vec4(1.0);
uniform vec4 _Emission : source_color = vec4(0.0);
uniform float _Shininess = 0.7;
ColorTexture2DWhite(MainTex)
STData(MainTex)

void fragment()
{
    ALBEDO = SampleSTTexture(MainTex, UV).rgb * _Color.rgb;
    EMISSION = _Emission.rgb * ALBEDO;
    METALLIC = 0.0;
    ROUGHNESS = 1.0;
    SPECULAR = 0.0;
}

void light()
{
    // unity's light color corresponds to godot's LIGHT_COLOR / PI (godot's lambert divides by PI, unity's doesn't)
    vec3 lightColor = LIGHT_COLOR * ATTENUATION / PI;
    float nl = max(dot(NORMAL, LIGHT), 0.0);
    DIFFUSE_LIGHT += lightColor * nl;
    // highlights sharper than this fall between the vertices in unity
    if (nl > 0.0 && _Shininess <= 1.0) SPECULAR_LIGHT += lightColor * _SpecColor.rgb * pow(max(dot(NORMAL, normalize(LIGHT + VIEW)), 0.0), _Shininess * 128.0);
}

#endif
