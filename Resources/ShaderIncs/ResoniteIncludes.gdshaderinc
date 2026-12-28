#include "ResoniteTextureHelpers.gdshaderinc"

#define lerp(a, b, v) mix(a, b, v)
#define saturate(v) clamp(v, 0.0, 1.0)
#define clip(v) if (v < 0.0) { discard; }

float median(float r, float g, float b)
{
	return max(min(r, g), min(max(r, g), b));
}

float Get2DClipping(vec2 position, vec4 clipRect)
{
    vec2 inside = step(clipRect.xy, position.xy) * step(position.xy, clipRect.zw);
    return inside.x * inside.y;
}

float _SceneLinearDepth(float depthSample, vec2 screenUv, mat4 invProjectionMatrix, vec3 vertex)
{
    vec3 ndc = vec3(screenUv * 2.0 - 1.0, depthSample);
    vec4 view = invProjectionMatrix * vec4(ndc, 1.0);
    view.xyz /= view.w;
    
    return -view.z;
}

// unity's vertex attributes that godot doesn't have, usable in vertex() only (see MeshAsset's custom channel layout)
// particles and trails don't have them, trails use the custom data for something else (ResoniteParticles)
#ifdef RENDERITE_PARTICLES_ONLY_UV
#define UnityUV2 vec2(0.0)
#define UnityUV3 vec2(0.0)
#else
#define UnityUV2 CUSTOM0.xy
#define UnityUV3 CUSTOM1.xy
#endif
// unity's normal and tangent as raw data, in unity space (text keeps dilate/outline in the normal, billboards their
// size/rotation, UI_CircleSegment its border color in the tangent). godot stores normals and tangents octahedral
// compressed (normalized, tangents keep only a sign), so MeshAsset keeps uncompressed copies in CUSTOM2 (tangent) and
// CUSTOM3.xyz (normal) for meshes that need them, with CUSTOM3.w saying which are there (1 = normal, 2 = tangent).
// otherwise the compressed ones are exact, so they're used instead
#ifdef RENDERITE_PARTICLES_ONLY_UV
#define _UnityRawFlags 0
#else
#define _UnityRawFlags int(CUSTOM3.w + 0.5)
#endif
#define UnityRawNormal ((_UnityRawFlags & 1) != 0 ? CUSTOM3.xyz : NORMAL * vec3(-1.0, 1.0, 1.0))
#define UnityRawTangent ((_UnityRawFlags & 2) != 0 ? CUSTOM2 : vec4(TANGENT * vec3(-1.0, 1.0, 1.0), -sign(dot(BINORMAL, cross(NORMAL, TANGENT)))))

#define SceneLinearDepth(depth) _SceneLinearDepth(texture(depth, SCREEN_UV).x, SCREEN_UV, INV_PROJECTION_MATRIX, VERTEX)
#define FragmentDepth (-VERTEX.z)

float _ConvertSRGBToLinear(float v)
{
    return v <= 0.04045 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4);
}

// unity's ConvertFloatProfileToLinear. profile: 0 = linear, 1 = sRGB, 2 = HDR sRGB
float ConvertFloatProfileToLinear(float v, int profile)
{
    if (profile == 0) return v;
    if (v < 1.0 && v > -1.0) return _ConvertSRGBToLinear(v);
    return profile == 2 ? pow(v, 1.0 / 1.5) : v;
}

// unity's ApplyVertexColor, converts vertex colors according to the _VERTEX_*_COLOR keywords
vec4 ApplyVertexColor(vec4 c)
{
    #if defined(_VERTEX_LINEAR_COLOR) || defined(_VERTEX_SRGB_COLOR) || defined(_VERTEX_HDRSRGB_COLOR) || defined(_VERTEX_HDRSRGBALPHA_COLOR)
    #if defined(_VERTEX_LINEAR_COLOR)
    int profile = 0;
    #elif defined(_VERTEX_SRGB_COLOR)
    int profile = 1;
    #else
    int profile = 2;
    #endif
    vec4 result = vec4(ConvertFloatProfileToLinear(c.r, profile), ConvertFloatProfileToLinear(c.g, profile), ConvertFloatProfileToLinear(c.b, profile), c.a);
    #ifdef _VERTEX_HDRSRGBALPHA_COLOR
    result.a = pow(c.a, 1.0 / 2.2);
    #endif
    return result;
    #else
    return c;
    #endif
}

#ifdef _VERTEXCOLORS
#define EVR_APPLY_VERTEX_COLORS_FRAG(c) c *= ApplyVertexColor(COLOR);
#else
#define EVR_APPLY_VERTEX_COLORS_FRAG(c) // no-op
#endif

#ifdef RECTCLIP
#define DefineRectClip varying vec2 Vert;
#else
#define DefineRectClip
#endif

#ifdef RECTCLIP
#define StartRectClip Vert = VERTEX.xy * vec2(-1,1);
#else
#define StartRectClip
#endif

#ifdef RECTCLIP
#define DoRectClip(T) clip(Get2DClipping(Vert, T ) - 0.1)
#else
#define DoRectClip(T)
#endif
