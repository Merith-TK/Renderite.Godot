shader_type spatial;
render_mode unshaded, cull_disabled;

// Port of Common/DepthProjection.shader
// displaces a grid mesh using a depth texture (grayscale, or encoded as hue with DEPTH_HUE), projected with a field of view.
// vertices next to large depth discontinuities, or outside the near/far clip, are discarded
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

#if !defined(DEPTH_GRAYSCALE) && !defined(DEPTH_HUE)
#define DEPTH_GRAYSCALE
#endif

ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2DZero(DepthTex)
STData(DepthTex)

uniform float _DepthFrom = 0.0;
uniform float _DepthTo = 1.0;
uniform vec4 _Angle = vec4(90.0, 60.0, 0.0, 0.0);
uniform float _NearClip = 0.0;
uniform float _FarClip = 1.0;
uniform float _DiscardThreshold = 0.01;
uniform float _DiscardOffset = 0.01;

varying float normDepth;
varying float depthDiff;

float SampleDepth(vec2 uv)
{
    vec4 c = SampleTextureLod(DepthTex, TransformTex(uv, _DepthTex_ST), 0.0);
    #ifdef DEPTH_GRAYSCALE
    return 1.0 - c.x;
    #else
    float cmax = max(max(c.r, c.g), c.b);
    float cmin = min(min(c.r, c.g), c.b);
    float delta = cmax - cmin;
    if (delta == 0.0) return 1.0;
    if (cmax == c.r) return fmod(((c.g - c.b) / delta), 6.0) / 6.0; // fmod is a macro, keep the parentheses
    if (cmax == c.g) return ((c.b - c.r) / delta + 2.0) / 6.0;
    return ((c.r - c.g) / delta + 4.0) / 6.0;
    #endif
}

void vertex()
{
    float depth = SampleDepth(UV);
    vec4 surroundDepth = vec4(
        SampleDepth(UV + vec2(_DiscardOffset, 0.0)),
        SampleDepth(UV + vec2(0.0, _DiscardOffset)),
        SampleDepth(UV - vec2(_DiscardOffset, 0.0)),
        SampleDepth(UV - vec2(0.0, _DiscardOffset)));

    float diff = abs(depth - surroundDepth.x);
    diff = max(diff, abs(depth - surroundDepth.y));
    diff = max(diff, abs(depth - surroundDepth.z));
    diff = max(diff, abs(depth - surroundDepth.w));

    depth = (depth + surroundDepth.x + surroundDepth.y + surroundDepth.z + surroundDepth.w) / 5.0;
    normDepth = depth;

    depth = log(depth + 1.0) / log(_DepthTo + 1.0) * depth;
    depth = (_DepthTo - _DepthFrom) * depth;
    depth += _DepthFrom;

    vec2 angle = (UV - 0.5) * tan((_Angle.xy / 180.0) * 3.1415);
    vec3 direction = vec3(angle, 1.0);

    // the projected position replaces the vertex position entirely, in unity's object space
    VERTEX = UnitySpace(direction * depth);
    depthDiff = diff;
}

void fragment()
{
    ApplyDepthOffset
    if (depthDiff > _DiscardThreshold || normDepth < _NearClip || normDepth > _FarClip) { discard; }

    vec4 col = SampleSTTexture(MainTex, UV);
    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
