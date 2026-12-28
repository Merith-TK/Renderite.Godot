// Shared implementation of PBSDisplace, PBSDisplaceSpecular, PBSDisplaceTransparent and PBSDisplaceSpecularTransparent
// (unity's SurfaceShaders.cginc vertDisplace + surf_metallic/surf_specular). Define PBS_SPECULAR / PBS_TRANSPARENT before including.
//
// VERTEX_OFFSET: pushes vertices along their normal by a texture, optionally scrolled by the object or vertex position
// (OBJECT_POS_OFFSET / VERTEX_POS_OFFSET). UV_OFFSET: offsets the surface UVs by a texture.

// unity's SAMPLER_REQUIRED: the other maps share the albedo's sampler, so any of them turns the albedo texture on
#if defined(_EMISSIONTEX) || defined(_METALLICMAP) || defined(_SPECULARMAP) || defined(_OCCLUSION)
#ifndef _ALBEDOTEX
#define _ALBEDOTEX
#endif
#endif

#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

MapTexture2DZero(VertexOffsetMap)
STData(VertexOffsetMap)
MapTexture2DZero(PositionOffsetMap)
STData(PositionOffsetMap)
MapTexture2DZero(UVOffsetMap)
STData(UVOffsetMap)

uniform float _VertexOffsetMagnitude = 0.1;
uniform float _VertexOffsetBias = 0.0;
uniform vec4 _PositionOffsetMagnitude = vec4(1.0, 1.0, 0.0, 0.0);
uniform float _UVOffsetMagnitude = 0.1;
uniform float _UVOffsetBias = 0.0;

void vertex()
{
    #ifdef VERTEX_OFFSET
    vec2 uv = UV;

    #if defined(OBJECT_POS_OFFSET)
    vec2 position = UnitySpace(MODEL_MATRIX[3].xyz).xz;
    #elif defined(VERTEX_POS_OFFSET)
    vec2 position = UnitySpace((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz).xz;
    #endif

    #if defined(OBJECT_POS_OFFSET) || defined(VERTEX_POS_OFFSET)
    uv += SampleTextureLod(PositionOffsetMap, TransformTex(position, _PositionOffsetMap_ST), 0.0).xy * _PositionOffsetMagnitude.xy;
    #endif

    float vertOffset = SampleTextureLod(VertexOffsetMap, TransformTex(uv, _VertexOffsetMap_ST), 0.0).x * _VertexOffsetMagnitude + _VertexOffsetBias;
    VERTEX += NORMAL * vertOffset;
    #endif
}

void fragment()
{
    ApplyDepthOffset
    PBSKeepBackFaceNormal

    vec2 uv = PBSMainUV(UV);
    #ifdef UV_OFFSET
    uv += SampleSTTexture(UVOffsetMap, UV).xy * _UVOffsetMagnitude + _UVOffsetBias;
    #endif

    PBSSurface s = PBSSampleSurface(uv, vec4(1.0));
    s.surface = PBSMultiValues(s.surface);
    PBSAlphaClip(s.color.a);
    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
