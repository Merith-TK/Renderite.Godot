// Shared implementation of PBSSlice, PBSSliceSpecular, PBSSliceTransparent and PBSSliceTransparentSpecular.
// Define PBS_SPECULAR / PBS_TRANSPARENT before including.
//
// Clips everything on the negative side of up to 8 planes (_Slicers, xyz = normal, w = offset, in unity world or object
// space), with a colored edge near the cut.

#if !defined(WORLD_SPACE) && !defined(OBJECT_SPACE)
#define WORLD_SPACE
#endif

#ifdef _DETAIL_NORMALMAP
#define PBS_USE_NORMAL_MAP
#endif

#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(DetailAlbedoMap)
STData(DetailAlbedoMap)
MapTexture2D(DetailNormalMap)
STData(DetailNormalMap)

uniform float _DetailNormalMapScale = 1.0;
uniform vec4 _EdgeColor : source_color = vec4(1.0);
uniform vec4 _EdgeEmissionColor : source_color = vec4(1.0);
uniform float _EdgeTransitionStart = 0.0;
uniform float _EdgeTransitionEnd = 0.1;
uniform vec4 _Slicers[8];

varying vec3 slicePosition;

void vertex()
{
    #ifdef OBJECT_SPACE
    slicePosition = UnitySpace(VERTEX);
    #else
    slicePosition = UnitySpace((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
    #endif
}

void fragment()
{
    ApplyDepthOffset
    float minDistance = 60000.0;
    for (int i = 0; i < 8; i++)
    {
        vec4 slicer = _Slicers[i];
        if (all(equal(slicer.xyz, vec3(0.0)))) break;
        minDistance = min(minDistance, dot(slicePosition, slicer.xyz) + slicer.w);
    }
    if (minDistance < 0.0) { discard; }

    float edgeLerp = 1.0 - clamp((minDistance - _EdgeTransitionStart) / (_EdgeTransitionEnd - _EdgeTransitionStart), 0.0, 1.0);

    vec2 uv = PBSMainUV(UV);

    PBSSurface s;
    s.color = mix(_Color, _EdgeColor, edgeLerp);
    #if defined(_ALBEDOTEX) || defined(_DETAIL_ALBEDOTEX)
    s.color *= SampleTexture(MainTex, uv);
    #ifdef _DETAIL_ALBEDOTEX
    s.color.rgb *= SampleSTTexture(DetailAlbedoMap, UV).rgb * UNITY_COLOR_SPACE_DOUBLE;
    #endif
    #endif
    PBSAlphaClip(s.color.a);

    #if defined(_NORMALMAP) || defined(_DETAIL_NORMALMAP)
    s.normal = UnpackScaleNormal(SampleTexture(NormalMap, uv), _NormalScale);
    #ifdef _DETAIL_NORMALMAP
    s.normal = BlendNormals(s.normal, UnpackScaleNormal(SampleSTTexture(DetailNormalMap, UV), _DetailNormalMapScale));
    #endif
    #else
    s.normal = vec3(0.0, 0.0, 1.0);
    #endif

    s.occlusion = PBSOcclusion(uv);
    s.surface = PBSSurfaceParams(uv);
    s.emission = mix(PBSEmission(uv).rgb, _EdgeEmissionColor.rgb, edgeLerp);

    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
