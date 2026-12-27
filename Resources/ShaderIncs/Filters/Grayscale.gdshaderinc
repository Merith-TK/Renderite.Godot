// Port of Filters/Grayscale.shader (and Grayscale_PerObject, see ResoniteFilter.gdshaderinc)
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform float _RatioR = 0.3;
uniform float _RatioG = 0.59;
uniform float _RatioB = 0.11;
uniform float _Lerp = 1.0;

#ifdef GRADIENT
ColorTexture2DBlack(Gradient)
#endif

void vertex()
{
    FilterVertex
}

void fragment()
{
    ApplyDepthOffset
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
    float grayscale = c.r * _RatioR + c.g * _RatioG + c.b * _RatioB;
#ifdef GRADIENT
    vec3 newColor = SampleTextureLod(Gradient, vec2(grayscale, 0.0), 0.0).rgb;
#else
    vec3 newColor = vec3(grayscale);
#endif
    c.rgb = mix(c.rgb, newColor, _Lerp);
    FilterOutput(c)
}
