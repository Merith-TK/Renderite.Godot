shader_type spatial;
// Port of Volume/VolumeUnlit.shader ("Volume/Unlit"): ray marches a 3D texture inside the mesh's unit cube, with optional
// slicing planes and highlight planes. See ResoniteVolume.gdshaderinc
// TextureManager doesn't upload 3D textures yet, so until it does (and defines RENDERITE_TEXTURE3D here, with the C# side
// binding _Volume) this renders nothing instead of marching an unbound texture

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteVolume.gdshaderinc"

// multi_compile defaults
#if !defined(ADDITIVE) && !defined(ADDITIVE_CUTOFF) && !defined(HIT_THRESHOLD)
#define ADDITIVE
#endif

#if defined(HIGHLIGHT1)
#define HIGHLIGHT_ITERATIONS 1
#elif defined(HIGHLIGHT2)
#define HIGHLIGHT_ITERATIONS 2
#elif defined(HIGHLIGHT3)
#define HIGHLIGHT_ITERATIONS 3
#elif defined(HIGHLIGHT4)
#define HIGHLIGHT_ITERATIONS 4
#endif

#if defined(SLICE1)
#define SLICE_ITERATIONS 1
#elif defined(SLICE2)
#define SLICE_ITERATIONS 2
#elif defined(SLICE3)
#define SLICE_ITERATIONS 3
#elif defined(SLICE4)
#define SLICE_ITERATIONS 4
#endif

#ifdef RENDERITE_TEXTURE3D
uniform sampler3D _Volume_Linear : filter_linear, repeat_disable;
#endif

uniform float _StepSize = 0.1;
uniform float _Gain = 0.1;
uniform float _Exp = 1.0;
uniform float _LowClip = 0.0;
uniform float _HighClip = 1.0;
uniform float _AccumulationCutoff = 100.0;
uniform float _HitThreshold = 0.5;

// unity object space planes
uniform vec4 _HighlightNormal[4];
uniform float _HighlightOffset[4];
uniform float _HighlightRange[4];
uniform vec4 _HighlightColor[4] : source_color;
uniform vec4 _SlicerNormal[4];
uniform float _SlicerOffset[4];

// the back face's object scale, unity computes the column lengths of unity_ObjectToWorld (mirroring doesn't change them)
varying vec3 volumeScale;

float cut(float v)
{
    return (v < 0.0 || v > 1.0) ? 0.0 : v;
}

vec4 rescale(vec4 c)
{
    c -= _LowClip;
    c /= _HighClip - _LowClip;
    return vec4(cut(c.x), cut(c.y), cut(c.z), cut(c.w));
}

float surf_distance(vec3 p, vec3 normal, float offset)
{
    return dot(p, normal) + offset;
}

void vertex()
{
    VolumeVertex
    volumeScale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
}

void fragment()
{
#ifndef RENDERITE_TEXTURE3D
    discard;
#else
    float sceneZ = SceneLinearDepth(_VolumeSceneDepth);
    float partZ = FragmentDepth;

    float endRatio = min(sceneZ / partZ, 1.0);

    vec3 camPos = volumeCamera;
    vec3 ndir = normalize(volumeOrigin - camPos);

    // start where the ray enters the cube (or at the camera when it's inside)
    vec3 pos = clamp_inside_unit_cube(camPos, ndir);
    vec3 dir = ndir * _StepSize;

    vec3 start = pos;
    float maxDist = distance(camPos, volumeOrigin);
    vec3 end = camPos + ndir * maxDist * endRatio;

    // total distance that needs to be travelled
    float dist = distance(start, end);

    if (distance(camPos, end) < distance(camPos, start)) discard;

    int steps = int(ceil(min(dist / _StepSize, 1024.0)));

    vec4 acc = vec4(0.0);
#ifdef HIT_THRESHOLD
    acc = vec4(0.0, 0.0, 0.0, -1.0);
#endif

    float gain = _Gain;
#if defined(ADDITIVE) || defined(ADDITIVE_CUTOFF)
    gain *= length(ndir * normalize(volumeScale)) * _StepSize;
#endif

    for (int f = 0; f < steps; f++)
    {
        // unity space texture coordinates
#ifdef ALPHA_CHANNEL
        vec4 c = vec4(textureLod(_Volume_Linear, pos + 0.5, 0.0).a);
#else
        vec4 c = textureLod(_Volume_Linear, pos + 0.5, 0.0);
#endif

        c = pow(rescale(c), vec4(_Exp)) * gain;

#ifdef SLICE_ITERATIONS
        for (int i = 0; i < SLICE_ITERATIONS; i++)
            if (surf_distance(pos, _SlicerNormal[i].xyz, _SlicerOffset[i]) < 0.0) c *= 0.0;
#endif

#ifdef HIGHLIGHT_ITERATIONS
        for (int i = 0; i < HIGHLIGHT_ITERATIONS; i++)
            if (abs(surf_distance(pos, _HighlightNormal[i].xyz, _HighlightOffset[i])) < _HighlightRange[i]) c *= _HighlightColor[i];
#endif

#if defined(ADDITIVE) || defined(ADDITIVE_CUTOFF)
        acc += c;
#elif defined(HIT_THRESHOLD)
        if ((c.x + c.y + c.z) * 0.3333 >= _HitThreshold)
        {
            acc = c;
            break;
        }
#endif

#ifdef ADDITIVE_CUTOFF
        if (((acc.x + acc.y + acc.z) * 0.3333) > _AccumulationCutoff) break;
#endif

        pos += dir;
    }

#ifdef HIT_THRESHOLD
    if (acc.a < 0.0) discard;
#endif

#ifdef ADDITIVE_CUTOFF
    acc.xyz /= min(1.0, _AccumulationCutoff);
#endif

    ALBEDO = acc.xyz;
    SetAlpha(1.0);
#endif
}
