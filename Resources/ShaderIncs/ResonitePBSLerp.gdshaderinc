// Shared implementation of PBSLerp and PBSLerpSpecular. Define PBS_SPECULAR before including.
//
// Blends between two full sets of surface properties, by _Lerp or a lerp texture (_LERPTEX, multiplied with _Lerp with _MULTI_VALUES).

#define DEFAULT_CULL_MODE 2
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

MapTexture2DOne(LerpTex)
STData(LerpTex)
ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(MainTex1)
STData(MainTex1)
MapTexture2D(NormalMap)
MapTexture2D(NormalMap1)
ColorTexture2DBlack(EmissionMap)
ColorTexture2DBlack(EmissionMap1)
MapTexture2DOne(Occlusion)
MapTexture2DOne(Occlusion1)

uniform float _Lerp = 0.0;
uniform vec4 _Color : source_color = vec4(1.0);
uniform vec4 _Color1 : source_color = vec4(1.0);
uniform float _NormalScale = 1.0;
uniform float _NormalScale1 = 1.0;
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform vec4 _EmissionColor1 : source_color = vec4(0.0);
uniform float _AlphaClip = 0.5;

#ifdef PBS_SPECULAR
ColorTexture2DWhite(SpecularMap)
ColorTexture2DWhite(SpecularMap1)
uniform vec4 _SpecularColor : source_color = vec4(1.0, 1.0, 1.0, 0.5);
uniform vec4 _SpecularColor1 : source_color = vec4(1.0, 1.0, 1.0, 0.5);
#else
MapTexture2DZero(MetallicMap)
MapTexture2DZero(MetallicMap1)
uniform float _Metallic = 0.0;
uniform float _Metallic1 = 0.0;
uniform float _Glossiness = 0.5;
uniform float _Glossiness1 = 0.5;
#endif


void fragment()
{
    ApplyDepthOffset
    #ifdef _LERPTEX
    float l = SampleSTTexture(LerpTex, UV).r;
    #ifdef _MULTI_VALUES
    l *= _Lerp;
    #endif
    #else
    float l = _Lerp;
    #endif

    vec2 uv0 = TransformTex(UV, _MainTex_ST);
    vec2 uv1 = TransformTex(UV, _MainTex1_ST);

    vec4 c0 = _Color;
    vec4 c1 = _Color1;
    #ifdef _ALBEDOTEX
    c0 *= SampleTexture(MainTex, uv0);
    c1 *= SampleTexture(MainTex1, uv1);
    #endif
    vec4 c = mix(c0, c1, l);

    #ifdef _ALPHACLIP
    if (c.a < _AlphaClip) { discard; }
    #endif

    #ifdef _NORMALMAP
    vec3 n0 = UnpackScaleNormal(SampleTexture(NormalMap, uv0), _NormalScale);
    vec3 n1 = UnpackScaleNormal(SampleTexture(NormalMap1, uv1), _NormalScale1);
    SetNormalMap(mix(n0, n1, l));
    #endif

    #ifdef _OCCLUSION
    AO = mix(SampleTexture(Occlusion, uv0).r, SampleTexture(Occlusion1, uv1).r, l);
    #endif

    vec3 e0 = _EmissionColor.rgb;
    vec3 e1 = _EmissionColor1.rgb;
    #ifdef _EMISSIONTEX
    e0 *= SampleTexture(EmissionMap, uv0).rgb;
    e1 *= SampleTexture(EmissionMap1, uv1).rgb;
    #endif
    EMISSION = mix(e0, e1, l);

    #ifdef PBS_SPECULAR
        #ifdef _SPECULARMAP
        vec4 s0 = SampleTexture(SpecularMap, uv0);
        vec4 s1 = SampleTexture(SpecularMap1, uv1);
        #ifdef _MULTI_VALUES
        s0 *= _SpecularColor;
        s1 *= _SpecularColor1;
        #endif
        #else
        vec4 s0 = _SpecularColor;
        vec4 s1 = _SpecularColor1;
        #endif
    vec4 surface = mix(s0, s1, l);
    #else
        #ifdef _METALLICMAP
        vec4 m0 = SampleTexture(MetallicMap, uv0);
        vec4 m1 = SampleTexture(MetallicMap1, uv1);
        #ifdef _MULTI_VALUES
        m0.r *= _Metallic;
        m0.a *= _Glossiness;
        m1.r *= _Metallic1;
        m1.a *= _Glossiness1;
        #endif
        vec4 m = mix(m0, m1, l);
        vec4 surface = vec4(m.r, 0.0, 0.0, m.a);
        #else
        vec4 surface = vec4(mix(_Metallic, _Metallic1, l), 0.0, 0.0, mix(_Glossiness, _Glossiness1, l));
        #endif
    #endif

    PBSLighting lighting = PBSResolveLighting(c.rgb, surface);
    PBSApplyLighting(lighting);
}
