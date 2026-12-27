// Port of Filters/ChannelMatrix.shader (and ChannelMatrix_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _LevelsR = vec4(0.0, 1.0, 0.0, 0.0);
uniform vec4 _LevelsG = vec4(0.0, 0.0, 1.0, 0.0);
uniform vec4 _LevelsB = vec4(1.0, 0.0, 0.0, 0.0);
uniform vec4 _ClampMin = vec4(0.0, 0.0, 0.0, 0.0);
uniform vec4 _ClampMax = vec4(2.0, 2.0, 2.0, 0.0);

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    // unity's float3x3(a, b, c) takes rows, so each output channel is dot(levels, color)
    c.rgb = vec3(dot(_LevelsR.xyz, c.rgb), dot(_LevelsG.xyz, c.rgb), dot(_LevelsB.xyz, c.rgb)) + vec3(_LevelsR.w, _LevelsG.w, _LevelsB.w);
    c.rgb = max(_ClampMin.xyz, c.rgb);
    c.rgb = min(_ClampMax.xyz, c.rgb);
    FilterOutput(c)
}
