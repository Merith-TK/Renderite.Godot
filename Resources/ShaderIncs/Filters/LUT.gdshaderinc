// Port of Filters/LUT.shader (and LUT_PerObject, see ResoniteFilter.gdshaderinc)
// TextureManager doesn't upload 3D textures yet, so until it does (and defines RENDERITE_TEXTURE3D here, with the C# side
// binding _LUT/_SecondaryLUT) this passes the screen through unchanged instead of sampling an unbound 3D texture
#include "res://Resources/ShaderIncs/ResoniteFilter.gdshaderinc"

#ifdef RENDERITE_TEXTURE3D
uniform sampler3D _LUT_Linear : filter_linear, repeat_disable;
#ifdef LERP
uniform float _Lerp = 0.0;
uniform sampler3D _SecondaryLUT_Linear : filter_linear, repeat_disable;
#endif
#endif

void vertex()
{
    FilterVertex
}

void fragment()
{
    FilterClip
    vec4 c = GrabScreen(SCREEN_UV);
#ifdef RENDERITE_TEXTURE3D
    // the LUT covers [0, 1], so HDR colors are scaled into range and back
    float gain = max(max(c.r, c.g), max(c.b, 1.0));
    if (gain > 1.0) c.rgb /= gain;
#ifdef SRGB
    c.rgb = pow(c.rgb, vec3(1.0 / 2.2));
#endif
#ifdef LERP
    vec3 c0 = textureLod(_LUT_Linear, c.rgb, 0.0).rgb;
    vec3 c1 = textureLod(_SecondaryLUT_Linear, c.rgb, 0.0).rgb;
    c.rgb = mix(c0, c1, _Lerp);
#else
    c.rgb = textureLod(_LUT_Linear, c.rgb, 0.0).rgb;
#endif
    c.rgb *= gain;
#endif
    FilterOutput(c)
}
