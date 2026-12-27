// Shared implementation of PBSMultiUV and PBSMultiUVSpecular. Define PBS_SPECULAR before including.
//
// Every texture can pick which UV channel it uses (_AlbedoUV, _NormalUV, ... 0 to 3).

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(SecondaryAlbedo)
STData(SecondaryAlbedo)
MapTexture2D(NormalMap)
STData(NormalMap)
ColorTexture2DBlack(EmissionMap)
STData(EmissionMap)
ColorTexture2DBlack(SecondaryEmissionMap)
STData(SecondaryEmissionMap)
MapTexture2DOne(OcclusionMap)
STData(OcclusionMap)

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _NormalScale = 1.0;
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform vec4 _SecondaryEmissionColor : source_color = vec4(0.0);
uniform float _AlphaClip = 0.5;

uniform float _AlbedoUV = 0.0;
uniform float _SecondaryAlbedoUV = 0.0;
uniform float _EmissionUV = 0.0;
uniform float _SecondaryEmissionUV = 0.0;
uniform float _NormalUV = 0.0;
uniform float _OcclusionUV = 0.0;

#ifdef PBS_SPECULAR
ColorTexture2DWhite(SpecularMap)
STData(SpecularMap)
uniform vec4 _SpecularColor : source_color = vec4(1.0, 1.0, 1.0, 0.5);
uniform float _SpecularUV = 0.0;
#else
MapTexture2DZero(MetallicMap)
STData(MetallicMap)
uniform float _Metallic = 0.0;
uniform float _Glossiness = 0.5;
uniform float _MetallicUV = 0.0;
#endif


varying vec4 albedoCoord;
varying vec4 emissionCoord;
varying vec4 normalOcclusionCoord;
varying vec2 surfaceCoord;

vec2 GetUV(vec2 uv0, vec2 uv1, vec2 uv2, vec2 uv3, float index)
{
    if (index < 1.0) return uv0;
    if (index < 2.0) return uv1;
    if (index < 3.0) return uv2;
    return uv3;
}
#define PickUV(index) GetUV(UV, UV2, UnityUV2, UnityUV3, index)

void vertex()
{
    // godot doesn't allow assigning a varying's components separately
    albedoCoord = vec4(
        TransformTex(PickUV(_AlbedoUV), _MainTex_ST),
        TransformTex(PickUV(_SecondaryAlbedoUV), _SecondaryAlbedo_ST));
    emissionCoord = vec4(
        TransformTex(PickUV(_EmissionUV), _EmissionMap_ST),
        TransformTex(PickUV(_SecondaryEmissionUV), _SecondaryEmissionMap_ST));
    normalOcclusionCoord = vec4(
        TransformTex(PickUV(_NormalUV), _NormalMap_ST),
        TransformTex(PickUV(_OcclusionUV), _OcclusionMap_ST));
    #ifdef PBS_SPECULAR
    surfaceCoord = TransformTex(PickUV(_SpecularUV), _SpecularMap_ST);
    #else
    surfaceCoord = TransformTex(PickUV(_MetallicUV), _MetallicMap_ST);
    #endif
}

void fragment()
{
    ApplyDepthOffset
    vec4 c = SampleTexture(MainTex, albedoCoord.xy) * _Color;
    #ifdef _DUAL_ALBEDO
    c *= SampleTexture(SecondaryAlbedo, albedoCoord.zw);
    #endif

    #ifdef _ALPHACLIP
    if (c.a < _AlphaClip) { discard; }
    #endif

    #ifdef _NORMALMAP
    SetNormalMap(UnpackScaleNormal(SampleTexture(NormalMap, normalOcclusionCoord.xy), _NormalScale));
    #endif

    #ifdef _OCCLUSION
    AO = SampleTexture(OcclusionMap, normalOcclusionCoord.zw).r;
    #endif

    #ifdef PBS_SPECULAR
    // the unity shader reads the specular color and map, but never assigns them to its output
    vec4 surface = vec4(0.0);
    #else
        #ifdef _METALLICMAP
        vec4 m = SampleTexture(MetallicMap, surfaceCoord);
        vec4 surface = vec4(m.r, 0.0, 0.0, m.a);
        #else
        vec4 surface = vec4(_Metallic, 0.0, 0.0, _Glossiness);
        #endif
    #endif

    vec3 emission = _EmissionColor.rgb;
    #if defined(_EMISSIONTEX) || defined(_DUAL_EMISSIONTEX)
    emission *= SampleTexture(EmissionMap, emissionCoord.xy).rgb;
    #endif
    #ifdef _DUAL_EMISSIONTEX
    emission += SampleTexture(SecondaryEmissionMap, emissionCoord.zw).rgb * _SecondaryEmissionColor.rgb;
    #endif
    EMISSION = emission;

    PBSLighting lighting = PBSResolveLighting(c.rgb, surface);
    PBSApplyLighting(lighting);
}
