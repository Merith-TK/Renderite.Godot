shader_type spatial;

// Port of PBSSpecular.shader (unity's Standard (Specular setup))
// specular inputs are converted to godot's metallic workflow, see SpecularToMetallic
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

#ifdef _SPECULARHIGHLIGHTS_OFF
render_mode specular_disabled;
#endif

ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(EmissionMap)
MapTexture2D(BumpMap)
MapTexture2DOne(OcclusionMap)
MapTexture2DZero(ParallaxMap)
ColorTexture2DWhite(SpecGlossMap)

MapTexture2DOne(DetailMask)
ColorTexture2DWhite(DetailAlbedoMap)
STData(DetailAlbedoMap)
MapTexture2D(DetailNormalMap)

uniform vec4 _Color = vec4(1.0);
uniform float _Cutoff = 0.5;
uniform float _Glossiness = 0.5;
uniform float _GlossMapScale = 1.0;
uniform vec4 _SpecColor = vec4(0.2, 0.2, 0.2, 1.0);
uniform float _BumpScale = 1.0;
uniform float _Parallax = 0.02;
uniform float _OcclusionStrength = 1.0;
uniform vec4 _EmissionColor = vec4(0.0, 0.0, 0.0, 1.0);
uniform float _DetailNormalMapScale = 1.0;
uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

void fragment()
{
    vec2 uv = UV;

    #ifdef _PARALLAXMAP
    vec3 view_dir = normalize(normalize(-VERTEX + EYE_OFFSET) * mat3(TANGENT, -BINORMAL, NORMAL));
    float depth = 1.0 - SampleTexture(ParallaxMap, UV).g;
    uv = uv - view_dir.xy * depth * _Parallax;
    #endif

    vec4 mainTex = SampleSTTexture(MainTex, uv);
    vec3 albedo = _Color.rgb * mainTex.rgb;
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
    float alpha = _Color.a;
    #else
    float alpha = _Color.a * mainTex.a;
    #endif

    #ifdef _DETAIL_MULX2
    // unity_ColorSpaceDouble in linear space
    float detailMask = SampleSTTextureData(DetailMask, MainTex, uv).a;
    vec3 detailAlbedo = SampleSTTexture(DetailAlbedoMap, uv).rgb * 4.59479380;
    albedo *= mix(vec3(1.0), detailAlbedo, detailMask);
    #endif

    SetAlpha(alpha);
    SetAlphaCutout(_Cutoff);

    #ifdef _SPECGLOSSMAP
    vec4 specGloss = SampleSTTextureData(SpecGlossMap, MainTex, uv);
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
    specGloss.a = mainTex.a;
    #endif
    specGloss.a *= _GlossMapScale;
    #else
    vec4 specGloss = vec4(_SpecColor.rgb, _Glossiness);
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
    specGloss.a = mainTex.a * _GlossMapScale;
    #endif
    #endif

    PBSLighting lighting = PBSResolveLighting(albedo, specGloss);
    PBSApplyLighting(lighting);

    #if defined(_NORMALMAP) || defined(_DETAIL_MULX2)
    vec3 normals = UnpackScaleNormal(SampleSTTextureData(BumpMap, MainTex, uv), _BumpScale);
    #if defined(_DETAIL_MULX2)
    normals = BlendNormals(normals, UnpackScaleNormal(SampleSTTextureData(DetailNormalMap, DetailAlbedoMap, uv), _DetailNormalMapScale));
    #endif
    SetNormalMap(normals);
    #endif

    AO = mix(1.0, SampleSTTextureData(OcclusionMap, MainTex, uv).g, _OcclusionStrength);

    #ifdef _EMISSION
    EMISSION = (_EmissionColor * SampleSTTextureData(EmissionMap, MainTex, uv)).rgb;
    #endif
}
