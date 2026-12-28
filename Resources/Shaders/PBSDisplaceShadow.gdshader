shader_type spatial;

// Port of PBSDisplaceShadow.shader
// the unity surface function is empty, so this renders black (unity's zero initialized surface output) and only really
// matters for the displaced shadow it casts
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

MapTexture2DZero(VertexOffsetMap)
STData(VertexOffsetMap)

uniform float _VertexOffsetMagnitude = 0.1;
uniform float _VertexOffsetBias = 0.0;

void vertex()
{
    float vertOffset = SampleTextureLod(VertexOffsetMap, TransformTex(UV, _VertexOffsetMap_ST), 0.0).x * _VertexOffsetMagnitude + _VertexOffsetBias;
    VERTEX += NORMAL * vertOffset;
}

void fragment()
{
    ALBEDO = vec3(0.0);
    METALLIC = 0.0;
    ROUGHNESS = 1.0;
}
