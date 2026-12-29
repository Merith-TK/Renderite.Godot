// Port of unity's Standard shader (UnityStandardInput.cginc), shared by PBSMetallic and PBSSpecular.
// Define PBS_SPECULAR before including for the specular setup.
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#define PBS_USE_OCCLUSION
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

#ifdef _SPECULARHIGHLIGHTS_OFF
render_mode specular_disabled;
#endif

ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(EmissionMap)
NormalTexture2D(BumpMap)
MapTexture2DOne(OcclusionMap)
MapTexture2DZero(ParallaxMap)

MapTexture2DOne(DetailMask)
ColorTexture2DGrey(DetailAlbedoMap)
STData(DetailAlbedoMap)
NormalTexture2D(DetailNormalMap)

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Cutoff = 0.5;
uniform float _Glossiness = 0.5;
uniform float _GlossMapScale = 1.0;
uniform float _BumpScale = 1.0;
uniform float _Parallax = 0.02;
uniform float _OcclusionStrength = 1.0;
uniform vec4 _EmissionColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float _DetailNormalMapScale = 1.0;
uniform float _UVSec = 0.0;

#ifdef PBS_SPECULAR
ColorTexture2DWhite(SpecGlossMap)
uniform vec4 _SpecColor : source_color = vec4(0.2, 0.2, 0.2, 1.0);
#else
MapTexture2DOne(MetallicGlossMap)
uniform float _Metallic = 0.0;
#endif

// the metallic/specular map's alpha, or the albedo's
float StandardSmoothness(float mapAlpha, float albedoAlpha)
{
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
    return albedoAlpha * _GlossMapScale;
    #elif defined(_METALLICGLOSSMAP) || defined(_SPECGLOSSMAP)
    return mapAlpha * _GlossMapScale;
    #else
    return _Glossiness;
    #endif
}

void fragment()
{
    ApplyDepthOffset
    PBSKeepBackFaceNormal

    vec2 uv = TransformTex(UV, _MainTex_ST);
    vec2 detailUv = TransformTex(_UVSec == 0.0 ? UV : UV2, _DetailAlbedoMap_ST);

    #ifdef _PARALLAXMAP
    {
        // ParallaxOffset1Step, the view direction is in tangent space
        vec3 viewDir = normalize(vec3(dot(VIEW, TANGENT), dot(VIEW, BINORMAL), dot(VIEW, NORMAL)));
        float height = SampleTexture(ParallaxMap, uv).g * _Parallax - _Parallax * 0.5;
        vec2 offset = height * viewDir.xy / (viewDir.z + 0.42);
        uv += offset;
        detailUv += offset;
    }
    #endif

    vec4 mainTex = SampleTexture(MainTex, uv);
    vec3 albedo = _Color.rgb * mainTex.rgb;
    #ifdef _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
    float alpha = _Color.a;
    #else
    float alpha = _Color.a * mainTex.a;
    #endif

    #ifdef _DETAIL_MULX2
    float detailMask = SampleTexture(DetailMask, uv).a;
    // unity's default is grey, which changes nothing. _DETAIL_MULX2 is also set if there's only a normal map
    if (_DetailAlbedoMap_Flags >= 0) albedo *= mix(vec3(1.0), SampleTexture(DetailAlbedoMap, detailUv).rgb * UNITY_COLOR_SPACE_DOUBLE, detailMask);
    #endif

    #ifdef PBS_SPECULAR
        #ifdef _SPECGLOSSMAP
        vec4 surface = SampleTexture(SpecGlossMap, uv);
        #else
        vec4 surface = vec4(_SpecColor.rgb, 0.0);
        #endif
    #else
        #ifdef _METALLICGLOSSMAP
        vec4 surface = SampleTexture(MetallicGlossMap, uv);
        #else
        // the property is marked [Gamma], so unity converts the value when it's set
        vec4 surface = vec4(_ConvertSRGBToLinear(_Metallic), 0.0, 0.0, 0.0);
        #endif
    #endif
    surface.a = StandardSmoothness(surface.a, mainTex.a);

    PBSLighting lighting = PBSResolveLighting(albedo, surface);
    #ifdef _ALPHAPREMULTIPLY_ON
    // unity's PreMultiplyAlpha: only the diffuse part fades, reflections stay
    float oneMinusReflectivity = 0.96 * (1.0 - lighting.metallic);
    lighting.albedo *= mix(alpha, 1.0, lighting.metallic);
    lighting.diffuseColor *= alpha;
    alpha = 1.0 - oneMinusReflectivity + alpha * oneMinusReflectivity;
    #endif
    #ifdef _NORMALMAP
    vec3 normal = UnpackScaleNormal(SampleTexture(BumpMap, uv), _BumpScale);
        #ifdef _DETAIL_MULX2
        vec3 detailNormal = UnpackScaleNormal(SampleTexture(DetailNormalMap, detailUv), _DetailNormalMapScale);
        normal = mix(normal, BlendNormals(normal, detailNormal), detailMask);
        #endif
    SetNormalMap(normal);
    #endif

    AO = mix(1.0, SampleTexture(OcclusionMap, uv).g, _OcclusionStrength);

    PBSApplyLighting(lighting);

    #ifdef _GLOSSYREFLECTIONS_OFF
    RADIANCE = vec4(0.0, 0.0, 0.0, 1.0);
    #endif

    #ifdef _EMISSION
    EMISSION = _EmissionColor.rgb * SampleTexture(EmissionMap, uv).rgb;
    #endif

    SetAlpha(alpha);
    SetAlphaCutout(_Cutoff);
}
