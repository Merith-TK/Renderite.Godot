// Port of Filters/Pixelate.shader (and Pixelate_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _Resolution = vec4(100.0, 100.0, 0.0, 0.0);

#ifdef RESOLUTION_TEX
MapTexture2DOne(ResolutionTex)
STData(ResolutionTex)
#endif

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
#ifdef RESOLUTION_TEX
    vec2 size = _Resolution.xy * SampleSTTexture(ResolutionTex, UV).rg;
#else
    vec2 size = _Resolution.xy;
#endif
    // unity's grab texture has V = 0 at the bottom, which changes where the blocks are when size isn't a whole number
    vec2 grabUv = round(vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y) * size) / size;
    FilterOutput(GrabScreen(vec2(grabUv.x, 1.0 - grabUv.y)))
}
