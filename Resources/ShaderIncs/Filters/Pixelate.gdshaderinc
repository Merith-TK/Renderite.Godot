// Port of Filters/Pixelate.shader (and Pixelate_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"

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
    FilterClip
#ifdef RESOLUTION_TEX
    vec2 size = _Resolution.xy * SampleSTTexture(ResolutionTex, UV).rg;
#else
    vec2 size = _Resolution.xy;
#endif
    vec2 grabUv = round(SCREEN_UV * size) / size;
    FilterOutput(GrabScreen(grabUv))
}
