// Port of Filters/Refract.shader (and Refract_PerObject, see ResoniteFilter.gdshaderinc), unity's
// evrCalculateRefractionCoords
#define FILTER_USE_DEPTH
#define FILTER_DEPTH_DIVISOR 0.0
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform float _RefractionStrength = 0.01;
uniform float _DepthBias = 0.01;
#ifdef _NORMALMAP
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
    vec2 screenUv = SCREEN_UV;
#ifdef _NORMALMAP
    vec3 viewNormal = FilterViewNormal(NORMAL, TANGENT, BINORMAL, UnpackScaleNormal(SampleSTTexture(NormalMap, UV), 1.0));
#else
    vec3 viewNormal = normalize(NORMAL);
#endif

    // fade the refraction out at the screen edges and where the surface is close to what's behind it
    vec2 vignettePos = saturate((1.0 - abs(screenUv * 2.0 - 1.0)) * 32.0);
    float refractStrength = mix(0.0, saturate(FilterDepthFade(screenUv)), vignettePos.x * vignettePos.y);

    // unity divides by the clip space w, which is the eye depth
    // (V = 0 is at the top in SCREEN_UV and at the bottom in unity's grab texture, so y is negated)
    vec2 grabUv = screenUv - (vec2(viewNormal.x, -viewNormal.y) / FragmentDepth) * (_RefractionStrength * refractStrength);

    // don't pull in things that are in front of the surface. unity compares the raw (reversed z) depth at the refracted
    // position against LinearEyeDepth(eye depth), which works out to about the fragment's own raw depth (near / depth),
    // so this uses FRAGCOORD.z. godot's depth buffer is reversed z too, so _DepthBias is in the same units
    if (texture(_FilterDepthTexture, grabUv).x > FRAGCOORD.z + _DepthBias) grabUv = screenUv;

    FilterOutput(GrabScreen(grabUv))
}
