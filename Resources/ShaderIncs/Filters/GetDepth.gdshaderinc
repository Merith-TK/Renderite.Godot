// Port of Filters/GetDepth.shader (and GetDepth_PerObject, see ResoniteFilter.gdshaderinc)
#define FILTER_USE_DEPTH
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform float _Multiply = 1.0;
uniform float _Offset = 0.0;
uniform float _ClipMin = 0.0;
uniform float _ClipMax = 1.0;

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    float depth = FilterSceneDepth(SCREEN_UV);
#ifdef CLIP
    depth -= _ClipMin;
    depth /= _ClipMax - _ClipMin;
#endif
    depth *= _Multiply;
    depth += _Offset;
    depth = saturate(depth);
    FilterOutput(vec4(vec3(depth), 1.0))
}
