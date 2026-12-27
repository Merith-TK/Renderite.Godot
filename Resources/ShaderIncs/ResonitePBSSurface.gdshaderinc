// Shared implementation of Resonite's simple PBS surface shaders (PBSDualSided, PBSRim, PBSStencil, PBSColorMask,
// PBSVertexColorTransparent and their Specular variants). These all share the same properties and keywords:
//   _ALBEDOTEX, _EMISSIONTEX, _NORMALMAP, _METALLICMAP / _SPECULARMAP, _OCCLUSION, _ALPHACLIP,
//   VCOLOR_ALBEDO, VCOLOR_EMIT, VCOLOR_METALLIC / VCOLOR_SPECULAR
//
// Define PBS_SPECULAR before including for the StandardSpecular variants, and PBS_TRANSPARENT for "alpha" variants
// (then call PBSApplyAlpha).
// Includes ResoniteIncludes and ResonitePBS, don't include those again.
#ifndef RESONITE_PBS_SURFACE
#define RESONITE_PBS_SURFACE

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2D(NormalMap)
ColorTexture2DBlack(EmissionMap)
MapTexture2DOne(OcclusionMap)

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _NormalScale = 1.0;
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform float _AlphaClip = 0.5;

#ifdef PBS_SPECULAR
ColorTexture2DWhite(SpecularMap)
#ifdef PBS_RAW_SPECULAR_COLOR
// the unity shader doesn't list it as a property, so unity doesn't decode it from sRGB
uniform vec4 _SpecularColor = vec4(0.0);
#else
uniform vec4 _SpecularColor : source_color = vec4(1.0, 1.0, 1.0, 0.5);
#endif
#else
MapTexture2DZero(MetallicMap)
uniform float _Metallic = 0.0;
uniform float _Glossiness = 0.5;
#endif

uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

struct PBSSurface
{
    vec4 color;      // albedo, alpha
    vec3 normal;     // tangent space, unity style
    float occlusion;
    vec4 surface;    // see PBSResolveLighting
    vec3 emission;
};

// unity's uv_MainTex, every texture in these shaders is sampled with it
vec2 PBSMainUV(vec2 uv)
{
    return TransformTex(uv, _MainTex_ST);
}

vec4 PBSAlbedo(vec2 uv)
{
    #ifdef _ALBEDOTEX
    return SampleTexture(MainTex, uv) * _Color;
    #else
    return _Color;
    #endif
}

vec3 PBSNormal(vec2 uv)
{
    #ifdef _NORMALMAP
    return UnpackScaleNormal(SampleTexture(NormalMap, uv), _NormalScale);
    #else
    return vec3(0.0, 0.0, 1.0);
    #endif
}

float PBSOcclusion(vec2 uv)
{
    #ifdef _OCCLUSION
    return SampleTexture(OcclusionMap, uv).r;
    #else
    return 1.0;
    #endif
}

vec4 PBSSurfaceParams(vec2 uv)
{
    #ifdef PBS_SPECULAR
        #ifdef _SPECULARMAP
        return SampleTexture(SpecularMap, uv);
        #else
        return _SpecularColor;
        #endif
    #else
        #ifdef _METALLICMAP
        vec4 m = SampleTexture(MetallicMap, uv);
        return vec4(m.r, 0.0, 0.0, m.a);
        #else
        return vec4(_Metallic, 0.0, 0.0, _Glossiness);
        #endif
    #endif
}

// _MULTI_VALUES: the metallic/specular map is multiplied with the values instead of replacing them
vec4 PBSMultiValues(vec4 surface)
{
    #if defined(_MULTI_VALUES) && defined(PBS_SPECULAR) && defined(_SPECULARMAP)
    surface *= _SpecularColor;
    #elif defined(_MULTI_VALUES) && !defined(PBS_SPECULAR) && defined(_METALLICMAP)
    surface.r *= _Metallic;
    surface.a *= _Glossiness;
    #endif
    return surface;
}

vec4 PBSEmission(vec2 uv)
{
    vec4 emission = _EmissionColor;
    #ifdef _EMISSIONTEX
    emission *= SampleTexture(EmissionMap, uv);
    #endif
    return emission;
}

PBSSurface PBSSampleSurface(vec2 uv, vec4 vertexColor)
{
    PBSSurface s;
    s.color = PBSAlbedo(uv);
    #ifdef VCOLOR_ALBEDO
    s.color *= vertexColor;
    #endif

    s.normal = PBSNormal(uv);
    s.occlusion = PBSOcclusion(uv);

    s.surface = PBSSurfaceParams(uv);
    #if defined(PBS_SPECULAR) && defined(VCOLOR_SPECULAR)
    s.surface *= vertexColor;
    #elif !defined(PBS_SPECULAR) && defined(VCOLOR_METALLIC)
    s.surface.r *= (vertexColor.r + vertexColor.g + vertexColor.b) * 0.333333;
    s.surface.a *= vertexColor.a;
    #endif

    vec4 emission = PBSEmission(uv);
    #ifdef VCOLOR_EMIT
    emission *= vertexColor;
    #endif
    s.emission = emission.rgb;
    return s;
}

float PBSRimFactor(vec3 viewNormal, vec3 view)
{
    return 1.0 - clamp(dot(normalize(view), viewNormal), 0.0, 1.0);
}

#ifdef _ALPHACLIP
#define PBSAlphaClip(a) if ((a) < _AlphaClip) { discard; }
#else
#define PBSAlphaClip(a)
#endif

// PBS_USE_NORMAL_MAP: apply s.normal even without _NORMALMAP (e.g. when a detail normal map is enabled)
#if defined(_NORMALMAP) || defined(PBS_USE_NORMAL_MAP)
#define PBSApplyNormal(n) SetNormalMap(n)
#else
#define PBSApplyNormal(n)
#endif

#ifdef _OCCLUSION
#define PBSApplyOcclusion(o) AO = o
#else
#define PBSApplyOcclusion(o)
#endif

// writes everything except alpha
#define PBSApplySurface(s) \
    PBSLighting _pbsLighting = PBSResolveLighting(s.color.rgb, s.surface); \
    PBSApplyNormal(s.normal); \
    PBSApplyOcclusion(s.occlusion); \
    PBSApplyLighting(_pbsLighting); \
    EMISSION = s.emission

#endif
