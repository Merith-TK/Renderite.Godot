shader_type spatial;
render_mode cull_disabled;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(EmissionMap)
MapTexture2DZero(BumpMap)
MapTexture2D(OcclusionMap)
MapTexture2DOne(MetallicGlossMap)

uniform vec4 _Color = vec4(1,1,1,1);
// Default 0, not 1: resolite's PBS translation defaults
// metallic to 0 when no map/scalar says otherwise. A
// default of 1 turned every surface whose _Metallic
// scalar had not landed into grey metal (docs/no-mod-rendering.md).
uniform float _Metallic = 0.0;
uniform float _Glossiness = 0.5;
uniform float _Cutoff = 0.0f;
uniform vec4 _EmissionColor = vec4(0,0,0,1);
uniform float _BumpScale = 1.0;
uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

void fragment()
{
    vec4 albedo = _Color * SampleSTTexture(MainTex, UV);
    #ifdef _VERTEXCOLORS
    albedo *= COLOR;
    #endif
    SetAlpha(albedo.a);
    SetAlphaCutout(_Cutoff);
    ALBEDO = albedo.rgb;
    
    #if defined(_NORMALMAP)
    vec3 normals = UnpackScaleNormal(SampleSTTextureData(BumpMap, MainTex, UV), _BumpScale);
    NORMAL_MAP = normals;
    #endif
    
    #ifdef _METALLICGLOSSMAP
    vec4 metallicGloss = SampleSTTextureData(MetallicGlossMap, MainTex, UV);
    METALLIC = metallicGloss.r * _Metallic;
    ROUGHNESS = 1.0 - (metallicGloss.a * _Glossiness);
    #else
    METALLIC = _Metallic;
    ROUGHNESS = 1.0 - _Glossiness;
    #endif

    #ifdef _EMISSION
    vec3 emissionColor = (_EmissionColor * SampleSTTextureData(EmissionMap, MainTex, UV)).rgb;
    EMISSION = emissionColor;
    #endif
}
