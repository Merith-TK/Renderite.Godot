shader_type spatial;
// Port of Testing/FaceExplodeShader.shader: a standard metallic surface pushed out along the vertex normals by _Explode

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
ColorTexture2DWhite(MainTex)
STData(MainTex)
uniform float _Glossiness = 0.5;
uniform float _Metallic = 0.0;
uniform float _Explode = 0.0;

void vertex()
{
    VERTEX += NORMAL * _Explode;
}

void fragment()
{
    vec4 c = SampleSTTexture(MainTex, UV) * _Color;
    ALBEDO = c.rgb;
    METALLIC = _Metallic;
    ROUGHNESS = 1.0 - _Glossiness;
}
