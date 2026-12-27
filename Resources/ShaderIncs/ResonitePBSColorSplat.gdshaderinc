// Shared implementation of PBSColorSplat and PBSColorSplatSpecular. Define PBS_SPECULAR before including.
//
// Splats 4 materials using the RGBA channels of _ColorMap, optionally sharpened by per-material heights (_HEIGHTMAP).
// Normal maps and metallic/gloss maps are packed two materials per texture.

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

MapTexture2DOne(ColorMap)
STData(ColorMap)
MapTexture2DOne(PackedHeightMap)

ColorTexture2DWhite(Albedo)
STData(Albedo)
ColorTexture2DWhite(Albedo1)
ColorTexture2DWhite(Albedo2)
ColorTexture2DWhite(Albedo3)

ColorTexture2DWhite(EmissionMap)
ColorTexture2DWhite(EmissionMap1)
ColorTexture2DWhite(EmissionMap2)
ColorTexture2DWhite(EmissionMap3)
MapTexture2DOne(PackedEmissionMap)

MapTexture2DZero(PackedNormalMap01)
MapTexture2DZero(PackedNormalMap23)

uniform vec4 _Color : source_color = vec4(1.0);
uniform vec4 _Color1 : source_color = vec4(1.0);
uniform vec4 _Color2 : source_color = vec4(1.0);
uniform vec4 _Color3 : source_color = vec4(1.0);
uniform float _HeightTransitionRange = 0.1;
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform vec4 _EmissionColor1 : source_color = vec4(0.0);
uniform vec4 _EmissionColor2 : source_color = vec4(0.0);
uniform vec4 _EmissionColor3 : source_color = vec4(0.0);
uniform float _NormalScale1 = 1.0;
uniform float _NormalScale2 = 1.0;
uniform float _NormalScale3 = 1.0;

#ifdef PBS_SPECULAR
// the specular variant calls the first normal scale _NormalScale0
uniform float _NormalScale0 = 1.0;
#define _COLORSPLAT_NORMAL_SCALE_0 _NormalScale0
ColorTexture2DWhite(SpecularMap)
ColorTexture2DWhite(SpecularMap1)
ColorTexture2DWhite(SpecularMap2)
ColorTexture2DWhite(SpecularMap3)
uniform vec4 _SpecularColor : source_color = vec4(0.5);
uniform vec4 _SpecularColor1 : source_color = vec4(0.5);
uniform vec4 _SpecularColor2 : source_color = vec4(0.5);
uniform vec4 _SpecularColor3 : source_color = vec4(0.5);
#else
uniform float _NormalScale = 1.0;
#define _COLORSPLAT_NORMAL_SCALE_0 _NormalScale
MapTexture2DZero(MetallicGloss01)
MapTexture2DZero(MetallicGloss23)
uniform float _Metallic = 0.0;
uniform float _Metallic1 = 0.0;
uniform float _Metallic2 = 0.0;
uniform float _Metallic3 = 0.0;
uniform float _Glossiness = 0.5;
uniform float _Glossiness1 = 0.5;
uniform float _Glossiness2 = 0.5;
uniform float _Glossiness3 = 0.5;
#endif


vec3 UnpackSplatNormal(vec2 packed, float scale)
{
    vec3 n;
    n.xy = (packed * 2.0 - 1.0) * scale;
    n.z = sqrt(1.0 - clamp(dot(n.xy, n.xy), 0.0, 1.0));
    return n;
}

void fragment()
{
    ApplyDepthOffset
    // every texture is sampled with _Albedo's UVs (unity's uv_Albedo), except the color map
    vec2 uv = TransformTex(UV, _Albedo_ST);

    vec4 map = SampleSTTexture(ColorMap, UV);

    #ifdef _HEIGHTMAP
    vec4 heights = SampleTexture(PackedHeightMap, uv);
    heights *= map; // multiply heights by the map contribution
    float maxHeight = max(max(heights.x, heights.y), max(heights.z, heights.w));
    heights -= maxHeight;
    heights += _HeightTransitionRange;
    heights /= _HeightTransitionRange;
    map = clamp(heights, 0.0, 1.0);
    #endif

    // normalize the map, so all components add up to 1
    map /= map.x + map.y + map.z + map.w;

    vec4 c = SampleTexture(Albedo, uv) * _Color * map.x
        + SampleTexture(Albedo1, uv) * _Color1 * map.y
        + SampleTexture(Albedo2, uv) * _Color2 * map.z
        + SampleTexture(Albedo3, uv) * _Color3 * map.w;

    vec4 e0 = _EmissionColor;
    vec4 e1 = _EmissionColor1;
    vec4 e2 = _EmissionColor2;
    vec4 e3 = _EmissionColor3;
    #if defined(_EMISSIONTEX)
    e0 *= SampleTexture(EmissionMap, uv);
    e1 *= SampleTexture(EmissionMap1, uv);
    e2 *= SampleTexture(EmissionMap2, uv);
    e3 *= SampleTexture(EmissionMap3, uv);
    #elif defined(_PACKED_EMISSIONTEX)
    vec4 packedEmission = SampleTexture(PackedEmissionMap, uv);
    e0 *= packedEmission.x;
    e1 *= packedEmission.y;
    e2 *= packedEmission.z;
    e3 *= packedEmission.w;
    #endif
    EMISSION = (e0 * map.x + e1 * map.y + e2 * map.z + e3 * map.w).rgb;

    #ifdef _PACKED_NORMALMAP
    vec4 n01 = SampleTexture(PackedNormalMap01, uv);
    vec4 n23 = SampleTexture(PackedNormalMap23, uv);
    vec3 n = UnpackSplatNormal(n01.xy, _COLORSPLAT_NORMAL_SCALE_0) * map.x
        + UnpackSplatNormal(n01.zw, _NormalScale1) * map.y
        + UnpackSplatNormal(n23.xy, _NormalScale2) * map.z
        + UnpackSplatNormal(n23.zw, _NormalScale3) * map.w;
    SetNormalMap(normalize(n));
    #endif

    #ifdef PBS_SPECULAR
        #ifdef _SPECULARMAP
        vec4 s0 = SampleTexture(SpecularMap, uv) * _SpecularColor;
        vec4 s1 = SampleTexture(SpecularMap1, uv) * _SpecularColor1;
        vec4 s2 = SampleTexture(SpecularMap2, uv) * _SpecularColor2;
        vec4 s3 = SampleTexture(SpecularMap3, uv) * _SpecularColor3;
        #else
        vec4 s0 = _SpecularColor;
        vec4 s1 = _SpecularColor1;
        vec4 s2 = _SpecularColor2;
        vec4 s3 = _SpecularColor3;
        #endif
    vec4 surface = s0 * map.x + s1 * map.y + s2 * map.z + s3 * map.w;
    #else
        vec2 m0 = vec2(_Metallic, _Glossiness);
        vec2 m1 = vec2(_Metallic1, _Glossiness1);
        vec2 m2 = vec2(_Metallic2, _Glossiness2);
        vec2 m3 = vec2(_Metallic3, _Glossiness3);
        #ifdef _METALLICMAP
        vec4 m01 = SampleTexture(MetallicGloss01, uv);
        vec4 m23 = SampleTexture(MetallicGloss23, uv);
        m0 *= m01.xy;
        m1 *= m01.zw;
        m2 *= m23.xy;
        m3 *= m23.zw;
        #endif
    vec2 m = m0 * map.x + m1 * map.y + m2 * map.z + m3 * map.w;
    vec4 surface = vec4(m.x, 0.0, 0.0, m.y);
    #endif

    PBSLighting lighting = PBSResolveLighting(c.rgb, surface);
    PBSApplyLighting(lighting);
}
