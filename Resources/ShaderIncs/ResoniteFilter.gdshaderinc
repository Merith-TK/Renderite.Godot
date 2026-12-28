// Shared parts of unity's Filters/*.shader (see Resources/ShaderIncs/Filters/ for the individual filters)
//
// Unity grabs the screen behind the filter with a GrabPass, either once per frame into _BackgroundTexture (the regular
// filters) or once per object into _GrabTexture (the _PerObject variants). Godot only has hint_screen_texture, which is a
// copy of the opaque pass (+ sky) taken before transparent objects are drawn, so both variants behave the same here, and
// filters don't see transparent objects or other filters behind them. The exception is UI drawn by a camera that only draws
// some objects, like the dash: there FilterBackdrop.cs draws what's behind the filter to _FilterBackdrop.
//
// Define before including:
// - FILTER_USE_DEPTH: declares the scene depth texture and _DepthDivisor (unity's _FADE_DEPTH), FILTER_DEPTH_DIVISOR
//   optionally overrides _DepthDivisor's default
// - FILTER_BLUR: declares the blur properties and FilterBlur (unity's _BLUR)
//
// Usage: FilterVertex in vertex(), FilterClip at the start of fragment(), then FilterOutput(color) at the end
#ifndef RESONITE_FILTER
#define RESONITE_FILTER
// for ResoniteSplatMark.gdshaderinc
#define ALWAYS_TRANSPARENT

render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

// no mipmaps, unity's grab texture doesn't have them (and they'd break the pixelate filter's derivatives)
uniform sampler2D _FilterScreenTexture : hint_screen_texture, filter_linear, repeat_disable;

uniform sampler2D _FilterBackdrop : filter_linear, repeat_disable;
uniform bool _HasFilterBackdrop = false;

vec4 GrabScreen(vec2 uv)
{
    return _HasFilterBackdrop ? textureLod(_FilterBackdrop, uv, 0.0) : texture(_FilterScreenTexture, uv);
}

// unity replaces the pixel including its alpha, so transparent parts of the UI stay transparent. godot always writes an alpha of
// 1 if there's no blending. so this blends (one, one minus alpha), and subtracts what remains of the pixel
#if BLEND_MODE == 0
render_mode blend_premul_alpha;
#ifndef COLOR_MASK_NONE
#define FilterAlpha(c) ALPHA = 1.0; if (_HasFilterBackdrop) { ALPHA = saturate((c).a); ALBEDO -= GrabScreen(SCREEN_UV).rgb * (1.0 - ALPHA); }
#endif
#endif
#ifndef FilterAlpha
#define FilterAlpha(c)
#endif

uniform vec4 _Rect = vec4(0.0, 0.0, 1.0, 1.0);
DefineRectClip

#define FilterVertex StartRectClip
#define FilterClip DoRectClip(_Rect);
#define FilterOutput(c) vec4 _filtered = c; ALBEDO = _filtered.rgb; ApplyColorMask FilterAlpha(_filtered)

#ifdef FILTER_USE_DEPTH
uniform sampler2D _FilterDepthTexture : hint_depth_texture, filter_nearest, repeat_disable;
#ifndef FILTER_DEPTH_DIVISOR
#define FILTER_DEPTH_DIVISOR 1.0
#endif
uniform float _DepthDivisor = FILTER_DEPTH_DIVISOR;

// linear eye depth of the scene at a screen position
#define FilterSceneDepth(uv) _SceneLinearDepth(texture(_FilterDepthTexture, uv).x, uv, INV_PROJECTION_MATRIX, VERTEX)

// unity's evrDepthFade: how far the scene is behind the fragment, in units of _DepthDivisor.
// refract defaults _DepthDivisor to 0, where unity divides by zero (any scene behind the fragment gives +inf, so fully
// faded in), this keeps that without producing NaN when the difference is 0 too
float _FilterDepthFade(float sceneDepth, float fragmentDepth)
{
    float difference = sceneDepth - fragmentDepth;
    if (abs(_DepthDivisor) < 1e-6) return difference > 0.0 ? 1e20 : (difference < 0.0 ? -1e20 : 0.0);
    return difference / _DepthDivisor;
}

#define FilterDepthFade(uv) _FilterDepthFade(FilterSceneDepth(uv), FragmentDepth)
#endif

#ifdef FILTER_BLUR
#include "res://Resources/ShaderIncs/ResonitePoissonDisc.gdshaderinc"

uniform float _Iterations = 4.0;
uniform vec4 _Spread = vec4(0.1, 0.1, 0.0, 0.0);

#ifdef SPREAD_TEX
MapTexture2DOne(SpreadTex)
STData(SpreadTex)
#endif

// unity's evrCalculateBlur. uv is the mesh uv (for the spread texture), depthFade from FilterDepthFade
vec4 FilterBlur(vec2 screenUv, vec2 uv, float depthFade)
{
#ifdef SPREAD_TEX
    vec2 spread = _Spread.xy * SampleSTTexture(SpreadTex, uv).rg;
#else
    vec2 spread = _Spread.xy;
#endif
    spread *= saturate(depthFade);

    // unity loops while n < iterations, so a fractional count takes one more sample but still divides by the float
    float iterations = max(_Iterations, 1.0);
    int count = int(ceil(iterations));
#ifdef POISSON_DISC
    count = min(count, 128);
#else
    float angleStep = TAU / iterations;
#endif

    vec4 c = vec4(0.0);
    for (int n = 0; n < count; n++)
    {
#ifdef POISSON_DISC
        vec2 offset = POISSON2D_SAMPLES[n] * 2.0 - 1.0;
#else
        float angle = angleStep * float(n);
        vec2 offset = vec2(-cos(angle), sin(angle));
#endif
        // y is negated because unity's grab texture has V = 0 at the bottom
        c += GrabScreen(screenUv + vec2(offset.x, -offset.y) * spread);
    }
    return c / iterations;
}
#endif

// view space normal for refraction, optionally perturbed by a normal map ([-1, 1] unity style, from UnpackScaleNormal).
// godot's NORMAL/TANGENT/BINORMAL are already in view space
vec3 FilterViewNormal(vec3 normal, vec3 tangent, vec3 binormal, vec3 bump)
{
    return normalize(tangent * bump.x + binormal * bump.y + normalize(normal) * bump.z);
}

#endif
