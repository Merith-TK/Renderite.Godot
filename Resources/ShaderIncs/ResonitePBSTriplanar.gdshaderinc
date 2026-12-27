// Shared implementation of PBSTriplanar, PBSTriplanarSpecular, PBSTriplanarTransparent and PBSTriplanarTransparentSpecular.
// Define PBS_SPECULAR / PBS_TRANSPARENT before including.
//
// Projects every texture along the world (_WORLDSPACE) or object (_OBJECTSPACE) axes. All the projection math is done in
// unity space so the UVs and blending match the unity renderer exactly, then the final normal is converted back.

#if !defined(_WORLDSPACE) && !defined(_OBJECTSPACE)
#define _WORLDSPACE
#endif

#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_WRITES_NORMAL
#define PBS_LIT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2D(NormalMap)
ColorTexture2DBlack(EmissionMap)
MapTexture2DOne(OcclusionMap)

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _NormalScale = 1.0;
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform float _TriBlendPower = 4.0;

#ifdef PBS_SPECULAR
ColorTexture2DWhite(SpecularMap)
uniform vec4 _SpecularColor : source_color = vec4(1.0, 1.0, 1.0, 0.5);
#else
MapTexture2DZero(MetallicMap)
uniform float _Metallic = 0.0;
uniform float _Glossiness = 0.5;
#endif


#ifdef _OBJECTSPACE
varying vec3 triplanarObjectPosition;
varying vec3 triplanarObjectNormal;
#endif

void vertex()
{
    #ifdef _OBJECTSPACE
    triplanarObjectPosition = UnitySpace(VERTEX);
    triplanarObjectNormal = UnitySpace(NORMAL);
    #endif
}

#define TriplanarSample(T, uvX, uvY, uvZ, blend) \
    (SampleTexture(T, uvX) * blend.x + SampleTexture(T, uvY) * blend.y + SampleTexture(T, uvZ) * blend.z)

void fragment()
{
    ApplyDepthOffset
    // godot flips NORMAL on back faces, undo that to get unity's interpolated vertex normal
    vec3 viewNormal = FRONT_FACING ? NORMAL : -NORMAL;

    #ifdef _WORLDSPACE
    vec3 pos = UnitySpace((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz);
    vec3 axisNormal = normalize(UnitySpace((INV_VIEW_MATRIX * vec4(viewNormal, 0.0)).xyz));
    #else
    vec3 pos = triplanarObjectPosition;
    vec3 axisNormal = normalize(triplanarObjectNormal);
    #endif

    vec3 triblend = clamp(pow(abs(axisNormal), vec3(_TriBlendPower)), 0.0, 1.0);
    triblend /= max(dot(triblend, vec3(1.0)), 0.0001);

    // note: unity uses _MainTex_ST.zy as the offset here, not zw
    vec2 uvX = pos.zy * _MainTex_ST.xy + _MainTex_ST.zy;
    vec2 uvY = pos.xz * _MainTex_ST.xy + _MainTex_ST.zy;
    vec2 uvZ = pos.xy * _MainTex_ST.xy + _MainTex_ST.zy;

    vec3 axisSign = vec3(axisNormal.x < 0.0 ? -1.0 : 1.0, axisNormal.y < 0.0 ? -1.0 : 1.0, axisNormal.z < 0.0 ? -1.0 : 1.0);

    // flip UVs horizontally to correct for back side projection (TRIPLANAR_CORRECT_PROJECTED_U)
    uvX.x *= axisSign.x;
    uvY.x *= axisSign.y;
    uvZ.x *= -axisSign.z;

    #ifdef _ALBEDOTEX
    vec4 col = TriplanarSample(MainTex, uvX, uvY, uvZ, triblend) * _Color;
    #else
    vec4 col = _Color;
    #endif

    #ifdef PBS_SPECULAR
        #ifdef _SPECULARMAP
        vec4 surface = TriplanarSample(SpecularMap, uvX, uvY, uvZ, triblend);
        #else
        vec4 surface = _SpecularColor;
        #endif
    #else
        #ifdef _METALLICMAP
        vec4 metal = TriplanarSample(MetallicMap, uvX, uvY, uvZ, triblend);
        vec4 surface = vec4(metal.r, 0.0, 0.0, metal.a);
        #else
        vec4 surface = vec4(_Metallic, 0.0, 0.0, _Glossiness);
        #endif
    #endif

    vec4 emit = _EmissionColor;
    #ifdef _EMISSIONTEX
    emit *= TriplanarSample(EmissionMap, uvX, uvY, uvZ, triblend);
    #endif

    #ifdef _OCCLUSION
    AO = TriplanarSample(OcclusionMap, uvX, uvY, uvZ, triblend).g;
    #endif

    #ifdef _NORMALMAP
    vec3 tnormalX = UnpackScaleNormal(SampleTexture(NormalMap, uvX), _NormalScale);
    vec3 tnormalY = UnpackScaleNormal(SampleTexture(NormalMap, uvY), _NormalScale);
    vec3 tnormalZ = UnpackScaleNormal(SampleTexture(NormalMap, uvZ), _NormalScale);

    // flip normal maps' x axis to account for flipped UVs
    tnormalX.x *= axisSign.x;
    tnormalY.x *= axisSign.y;
    tnormalZ.x *= -axisSign.z;

    vec3 absVertNormal = abs(axisNormal);

    // swizzle world normals to match tangent space and apply reoriented normal mapping blend
    tnormalX = BlendRNM(vec3(axisNormal.zy, absVertNormal.x), tnormalX);
    tnormalY = BlendRNM(vec3(axisNormal.xz, absVertNormal.y), tnormalY);
    tnormalZ = BlendRNM(vec3(axisNormal.xy, absVertNormal.z), tnormalZ);

    // apply world space sign to tangent space Z
    tnormalX.z *= axisSign.x;
    tnormalY.z *= axisSign.y;
    tnormalZ.z *= axisSign.z;

    // swizzle tangent normals to match the axis normal and blend together
    vec3 unityNormal = normalize(tnormalX.zyx * triblend.x + tnormalY.xzy * triblend.y + tnormalZ.xyz * triblend.z);

    // back to godot's view space
    #ifdef _WORLDSPACE
    vec3 worldNormal = UnitySpace(unityNormal);
    #else
    vec3 worldNormal = mat3(MODEL_MATRIX) * UnitySpace(unityNormal);
    #endif
    vec3 mappedNormal = normalize(mat3(VIEW_MATRIX) * worldNormal);
    // unity negates the tangent space Z for back faces, which mirrors the normal on the surface but keeps the bumps' direction
    NORMAL = FRONT_FACING ? mappedNormal : reflect(mappedNormal, viewNormal);
    #endif

    PBSLighting lighting = PBSResolveLighting(col.rgb, surface);
    PBSApplyLighting(lighting);
    EMISSION = emit.rgb;
    PBSApplyAlpha(col.a);
}
