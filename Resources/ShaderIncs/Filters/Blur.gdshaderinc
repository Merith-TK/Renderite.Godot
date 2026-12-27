// Port of Filters/Blur.shader (and Blur_PerObject, see ResoniteFilter.gdshaderinc)
#define FILTER_USE_DEPTH
#define FILTER_BLUR
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

#if defined(REFRACT) || defined(REFRACT_NORMALMAP)
uniform float _RefractionStrength = 0.01;
#endif
#ifdef REFRACT_NORMALMAP
MapTexture2D(NormalMap)
STData(NormalMap)
#endif

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    vec2 grabUv = SCREEN_UV;
#if defined(REFRACT) || defined(REFRACT_NORMALMAP)
#ifdef REFRACT_NORMALMAP
    vec3 viewNormal = FilterViewNormal(NORMAL, TANGENT, BINORMAL, UnpackScaleNormal(SampleSTTexture(NormalMap, UV), 1.0));
#else
    vec3 viewNormal = normalize(NORMAL);
#endif
    // unity divides by the clip space w, which is the eye depth
    // (V = 0 is at the top in SCREEN_UV and at the bottom in unity's grab texture, so y is negated)
    grabUv -= (vec2(viewNormal.x, -viewNormal.y) / FragmentDepth) * _RefractionStrength;
#endif
    FilterOutput(FilterBlur(grabUv, UV, FilterDepthFade(grabUv)))
}
