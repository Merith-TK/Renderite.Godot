// Port of Xiexe's XSToon 2.0 (Xiexes/Main/CGIncludes: XSDefines, XSHelperFunctions, XSLightingFunctions, XSLighting,
// XSVert, XSGeom, XSFrag).
//
// Lighting: XSToon does everything itself in unity's forward base / add passes. Here light() does the per light terms
// (ramp diffuse, shadow rim, GGX specular, rim light, subsurface scattering, lit outlines) and godot does the indirect
// lighting: its ambient stands in for XSToon's light probe color (ShadeSH9), and its reflections for the PBR reflection
// probe sampling (METALLIC/ROUGHNESS are set to match). Differences:
// - lights are bent towards the ambient light, but only directional ones. without a directional light, the ambient light is
//   used as one, see XSHighlights and ambientDiffuse
// - the ambient part of reflections and the matcap is darkened by the main light's ramp, but not by its shadows
// - the rim's environment tint (_RimCubemapTint) has no environment sample
//
// Define before including (from the shader variant files):
// - Cutout, AlphaBlend (Fade), Transparent, AlphaToMask (+ Masked), Dithered: alpha modes
// - XS_OUTLINE: outlines (unity's geometry shader, "Geometry"), drawn as a second pass ("// RENDERITE_PASSES _XSOutline 1 0",
//   first, so it stays behind transparent surfaces)
//   of the hull extruded along the normals, keeping its back faces
// - XS_WIREFRAME: the WireframeOverride plugin (draws the triangles as lines), uses the barycentric mesh variant
// - XS_BLEND_PROPERTY: blending comes from the _SrcBlendBase and _DstBlendBase properties instead of the alpha mode
// - XS_CULL_PROPERTY: culling comes from the _Culling property (the Toon2.0 variants) instead of _Cull
// Culling is done in fragment() (render_mode cull_disabled) so the outline pass can keep the hull's back faces.
#ifndef RESONITE_XSTOON
#define RESONITE_XSTOON

render_mode cull_disabled;
// godot would dim reflections where there's little ambient light
render_mode specular_occlusion_disabled;

// XSToon2.0 and XSToon2.0_Outlined blend by property (BLEND_MODE), no matter their keywords. the others have it fixed
#if defined(XS_BLEND_PROPERTY) && defined(BLEND_MODE)
#if BLEND_MODE == 2
#define XS_BLEND
render_mode blend_mix;
#elif BLEND_MODE == 3
#define XS_BLEND
render_mode blend_premul_alpha;
#elif BLEND_MODE == 4
#define XS_BLEND
#define XS_BLEND_IGNORES_ALPHA
render_mode blend_add;
#elif BLEND_MODE == 5
#define XS_BLEND
render_mode blend_mul;
#endif
#elif defined(AlphaBlend)
#define XS_BLEND
render_mode blend_mix;
#elif defined(Transparent)
#define XS_BLEND
render_mode blend_premul_alpha;
#elif defined(AlphaToMask)
// to one, because the coverage already is the transparency. godot draws this in the transparent pass, so depth needs to be on
render_mode alpha_to_coverage_and_one, depth_draw_always;
#endif

#ifdef XS_BLEND
// (nested, since godot also evaluates "ZWRITE_MODE == 0" in && and #elif when ZWRITE_MODE isn't defined, and fails)
#ifdef ZWRITE_MODE
#if ZWRITE_MODE == 0
render_mode depth_draw_always;
#else
render_mode depth_draw_never;
#endif
#else
render_mode depth_draw_never;
#endif
#endif

// unity's keyword has the same name as godot's normal map output, so writing to that wouldn't compile
#ifdef NORMAL_MAP
#undef NORMAL_MAP
#define XS_NORMAL_MAP
#endif

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#ifdef XS_WIREFRAME
#include "res://Resources/ShaderIncs/ResoniteWireframe.gdshaderinc"
#endif

#ifdef OCCLUSION_METALLIC
#define OCCLUSION_MAP
#define METALLICGLOSS_MAP
#endif
#ifdef RAMPMASK_OUTLINEMASK_THICKNESS
#define RAMP_MASK
#define OUTLINE_MASK
#define THICKNESS_MAP
#endif

#ifdef XS_CULL_PROPERTY
uniform float _Culling = 2.0;
#define XSCullMode int(_Culling + 0.5)
#else
#ifndef CULL_MODE
#define CULL_MODE 2
#endif
#define XSCullMode CULL_MODE
#endif

#ifdef XS_OUTLINE
uniform float _XSOutline = 0.0;
#define XSIsOutline (_XSOutline > 0.5)
#else
#define XSIsOutline false
#endif

ColorTexture2DWhite(MainTex)
STData(MainTex)
uniform float _Saturation = 1.0;
#include "res://Resources/ShaderIncs/GodotReflection.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Cutoff = 0.5;
NormalTexture2D(BumpMap)
STData(BumpMap)
uniform float _BumpScale = 1.0;
MapTexture2DOne(MetallicGlossMap)
STData(MetallicGlossMap)
ColorTexture2DBlack(Matcap)
// some variants mark these as HDR, and unity doesn't decode HDR colors
#ifdef XS_HDR_COLORS
#define XS_COLOR
#else
#define XS_COLOR : source_color
#endif
uniform vec4 _MatcapTint XS_COLOR = vec4(1.0);
uniform float _Metallic = 0.0;
uniform float _Glossiness = 0.0;
uniform float _Reflectivity = 1.0;
ColorTexture2DWhite(EmissionMap)
STData(EmissionMap)
uniform vec4 _EmissionColor XS_COLOR = vec4(0.0);
uniform vec4 _RimColor : source_color = vec4(1.0);
uniform float _RimAlbedoTint = 0.0;
uniform float _RimCubemapTint = 0.0;
uniform float _RimAttenEffect = 1.0;
uniform float _RimIntensity = 0.0;
uniform float _RimRange = 0.7;
uniform float _RimThreshold = 0.1;
uniform float _RimSharpness = 0.1;
uniform float _SpecularIntensity = 0.0;
uniform float _SpecularArea = 0.5;
uniform float _SpecularAlbedoTint = 1.0;
MapTexture2DZero(RampSelectionMask)
ColorTexture2DWhite(Ramp)
uniform float _ShadowSharpness = 0.5;
uniform vec4 _ShadowRim : source_color = vec4(1.0);
uniform float _ShadowRimRange = 0.7;
uniform float _ShadowRimThreshold = 0.1;
uniform float _ShadowRimSharpness = 0.3;
uniform float _ShadowRimAlbedoTint = 0.0;
MapTexture2DOne(OcclusionMap)
STData(OcclusionMap)
uniform vec4 _OcclusionColor : source_color = vec4(0.0);
uniform float _OutlineAlbedoTint = 0.0;
// unity's property is misnamed _OutlineEmissiveues, the shader reads _OutlineEmissive
uniform float _OutlineEmissive = 0.0;
MapTexture2DOne(OutlineMask)
uniform float _OutlineWidth = 1.0;
uniform vec4 _OutlineColor XS_COLOR = vec4(0.0, 0.0, 0.0, 1.0);
MapTexture2DOne(ThicknessMap)
STData(ThicknessMap)
uniform vec4 _SSColor : source_color = vec4(0.0);
uniform float _SSDistortion = 1.0;
uniform float _SSPower = 1.0;
uniform float _SSScale = 1.0;
uniform float _UVSetAlbedo = 0.0;
uniform float _UVSetNormal = 0.0;
uniform float _UVSetMetallic = 0.0;
uniform float _UVSetThickness = 0.0;
uniform float _UVSetOcclusion = 0.0;
uniform float _UVSetEmission = 0.0;
#if defined(Masked) || defined(Dithered)
ColorTexture2DWhite(CutoutMask)
#endif
#ifdef Dithered
uniform float _FadeDither = 0.0;
uniform float _FadeDitherDistance = 0.0;
#endif

// see GlobalLighting.cs, the directions are in world space. w of the main light is 0 if there's no directional light
global uniform vec3 renderite_ambient_direction;
global uniform vec3 renderite_ambient_color;
global uniform vec4 renderite_main_light;
varying vec3 xsAmbientDirection; // in view space

const vec3 XS_GRAYSCALE = vec3(0.2125, 0.7154, 0.0721);

// fragment -> light
varying vec3 xsVertexNormal; // to know how much shorter it gets by interpolating it
varying vec3 xsDiffuseColor; // the texture color (for tints)
varying vec3 xsAlbedo;       // the diffuse color after metallic darkening (subsurface scattering)
varying float xsRampMask;
varying float xsThickness;
varying vec3 xsOcclusion;
varying vec3 xsMatcap;
varying float xsRoughness;   // XSToon's remapped roughness (metallicSmoothness.w)

#define XSUV(set) (int(set) == 0 ? xsUv : xsUv2)

float XSDither8x8Bayer(int x, int y)
{
    const float dither[64] = float[](
        1.0, 49.0, 13.0, 61.0, 4.0, 52.0, 16.0, 64.0,
        33.0, 17.0, 45.0, 29.0, 36.0, 20.0, 48.0, 32.0,
        9.0, 57.0, 5.0, 53.0, 12.0, 60.0, 8.0, 56.0,
        41.0, 25.0, 37.0, 21.0, 44.0, 28.0, 40.0, 24.0,
        3.0, 51.0, 15.0, 63.0, 2.0, 50.0, 14.0, 62.0,
        35.0, 19.0, 47.0, 31.0, 34.0, 18.0, 46.0, 30.0,
        11.0, 59.0, 7.0, 55.0, 10.0, 58.0, 6.0, 54.0,
        43.0, 27.0, 39.0, 23.0, 42.0, 26.0, 38.0, 22.0);
    return dither[y * 8 + x] / 64.0;
}

// y points up like in unity
float XSCalcDither(vec2 pixel)
{
    ivec2 p = ivec2(mod(floor(pixel), 8.0));
    return XSDither8x8Bayer(p.x, p.y);
}

// unity's matcapSample, in unity world space
vec2 XSMatcapSample(vec3 worldUp, vec3 viewDirection, vec3 normalDirection)
{
    vec3 worldViewUp = normalize(worldUp - viewDirection * dot(viewDirection, worldUp));
    vec3 worldViewRight = normalize(cross(viewDirection, worldViewUp));
    return vec2(dot(worldViewRight, normalDirection), dot(worldViewUp, normalDirection)) * 0.5 + 0.5;
}

// unity's SmithJointGGXVisibilityTerm (the approximation)
float XSSmithJointGGXVisibility(float ndl, float ndv, float roughness)
{
    float a = roughness;
    float lambdaV = ndl * (ndv * (1.0 - a) + a);
    float lambdaL = ndv * (ndl * (1.0 - a) + a);
    return 0.5 / (lambdaV + lambdaL + 1e-5);
}

// calcShadowRim
vec3 XSShadowRim(float ndl, float vdn, vec3 indirect, vec3 diffuseColor)
{
    float intensity = saturate(1.0 - vdn) * pow(max(1.0 - ndl, 0.0), _ShadowRimThreshold * 2.0);
    intensity = smoothstep(_ShadowRimRange - _ShadowRimSharpness, _ShadowRimRange + _ShadowRimSharpness, intensity);
    return mix(vec3(1.0), _ShadowRim.rgb * mix(vec3(1.0), diffuseColor, _ShadowRimAlbedoTint) + indirect * 0.1, intensity);
}

// everything a light adds except for its diffuse light and the matcap. indirect is the color of the ambient light
vec3 XSHighlights(vec3 normal, vec3 view, vec3 lightDir, vec3 lightCol, float attenuation, vec3 indirect, vec3 diffuseColor, vec3 albedo, float thickness)
{
    vec3 halfVector = normalize(lightDir + view);
    float ndl = dot(normal, lightDir);
    float vdn = abs(dot(view, normal));
    float ndh = max(dot(normal, halfVector), 0.0);
#ifndef XS_NORMAL_MAP
    // unity doesn't normalize the interpolated normal here, which matters for small highlights
    ndh *= length(xsVertexNormal);
#endif
    float ldh = max(dot(lightDir, halfVector), 0.0);

    // rim light
    float rimIntensity = ndl < 0.0 ? 0.0 : saturate(1.0 - vdn) * pow(ndl, _RimThreshold);
    rimIntensity = smoothstep(_RimRange - _RimSharpness, _RimRange + _RimSharpness, rimIntensity);
    vec3 rim = rimIntensity * _RimIntensity * (lightCol + indirect);
    rim *= mix(vec3(1.0), attenuation + indirect, _RimAttenEffect);
    rim *= _RimColor.rgb * mix(vec3(1.0), diffuseColor, _RimAlbedoTint);

    // direct specular (GGX)
    float smoothness = max(0.01, _SpecularArea);
    smoothness *= 1.7 - 0.7 * smoothness;
    float sndl = saturate(ndl);
    float specRoughness = 1.0 - smoothness;
    float v = XSSmithJointGGXVisibility(sndl, vdn, specRoughness);
    // XSToon's F_Schlick with a zero specular color (the exponent is -5.55473 * VoH - 6.98316 * VoH, sic)
    float f = exp2((-5.55473 * ldh) - (6.98316 * ldh));
    float a2 = specRoughness * specRoughness;
    a2 *= a2;
    float dTerm = (ndh * a2 - ndh) * ndh + 1.0;
    float d = (1.0 / PI) * a2 / (dTerm * dTerm + 1e-7);
    float specular = (max(0.0, v * d * PI * sndl) * f * attenuation) * _SpecularIntensity;
    vec3 directSpecular = specular * attenuation * lightCol;
    directSpecular = mix(directSpecular, directSpecular * diffuseColor, _SpecularAlbedoTint);

    vec3 result = max(directSpecular, rim);

    // subsurface scattering
    if (any(greaterThan(_SSColor.rgb, vec3(0.0))))
    {
        float ssAttenuation = saturate(attenuation * (ndl * 0.5 + 0.5));
        vec3 h = normalize(lightDir + normal * _SSDistortion);
        float vdh = pow(saturate(dot(view, -h)), _SSPower);
        vec3 i = _SSColor.rgb * (vdh + indirect) * ssAttenuation * _SSScale * thickness;
        result += max(vec3(0.0), lightCol * i * albedo);
    }
    return result;
}

void vertex()
{
#ifdef XS_WIREFRAME
    WireframeVertex
#endif
    xsVertexNormal = normalize(NORMAL);
#ifdef XS_OUTLINE
    if (XSIsOutline)
    {
        float outlineWidth = _OutlineWidth * 0.01;
#ifdef OUTLINE_MASK
        outlineWidth *= SampleTextureLod(OutlineMask, UV, 0.0).r;
#endif
        vec3 worldPos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
        outlineWidth *= min(distance(worldPos, CAMERA_POSITION_WORLD) * 3.0, 1.0);
        VERTEX += normalize(NORMAL) * outlineWidth;
    }
#endif
}

void fragment()
{
    ApplyDepthOffset
    vec2 xsUv = UV;
    vec2 xsUv2 = UV2;
    // culling (and the outline pass keeping only the hull's back faces, like unity's reversed outline triangles)
    int cullMode = XSCullMode;
#ifndef XS_WIREFRAME
    if (XSIsOutline)
    {
        if (FRONT_FACING || cullMode == 1) discard;
    }
    else
    {
        if ((cullMode == 2 && !FRONT_FACING) || (cullMode == 1 && FRONT_FACING)) discard;
    }
#else
    // unity draws the triangles as line strips v0 -> v1 -> v2 (not closing the triangle), 1 pixel wide
    vec3 lineDistances = WireframeScreenDistances(wireframeBarycentric);
    // unity draws two edges of each triangle as lines, sqrt(2) pixels wide with antialiasing. they reach into the
    // neighboring triangle, so both sides draw their half here
    if (min(lineDistances.x, min(lineDistances.y, lineDistances.z)) > 1.4) discard;
    // lines have no back side in unity
    if (!FRONT_FACING) NORMAL = -NORMAL;
    // the texture is sampled on the line itself, which often runs along edges in it. the offset is in pixels
    vec3 b = wireframeBarycentric;
    vec3 bx = dFdx(b);
    vec3 by = dFdy(b);
    int nearest = lineDistances.x < lineDistances.y ? (lineDistances.x < lineDistances.z ? 0 : 2) : (lineDistances.y < lineDistances.z ? 1 : 2);
    vec2 gradient = vec2(bx[nearest], by[nearest]);
    vec2 toLine = -b[nearest] * gradient / max(dot(gradient, gradient), 1e-12);
    xsUv += dFdx(UV) * toLine.x + dFdy(UV) * toLine.y;
    xsUv2 += dFdx(UV2) * toLine.x + dFdy(UV2) * toLine.y;
#endif

    vec4 albedo = SampleTexture(MainTex, XSUV(_UVSetAlbedo) * _MainTex_ST.xy + _MainTex_ST.zw) * _Color;
#ifdef VERTEX_COLOR_ALBEDO
    albedo.rgb *= COLOR.rgb;
#endif

    float metallic = _Metallic;
    float gloss = _Glossiness;
#ifdef METALLICGLOSS_MAP
    vec4 metallicGlossMap = SampleTexture(MetallicGlossMap, XSUV(_UVSetMetallic) * _MetallicGlossMap_ST.xy + _MetallicGlossMap_ST.zw);
    gloss *= metallicGlossMap.a;
    metallic *= metallicGlossMap.r;
#endif
    float roughness = 1.0 - gloss;
    xsRoughness = roughness * (1.7 - 0.7 * roughness);

#ifdef XS_NORMAL_MAP
    NORMAL = TangentToViewNormal(UnpackScaleNormal(SampleTexture(BumpMap, XSUV(_UVSetNormal) * _BumpMap_ST.xy + _BumpMap_ST.zw), _BumpScale));
#endif

    vec3 diffuseColor = mix(vec3(dot(albedo.rgb, XS_GRAYSCALE)), albedo.rgb, _Saturation);
    xsDiffuseColor = diffuseColor;
    xsAlbedo = diffuseColor * (1.0 - metallic);

#ifdef RAMP_MASK
    xsRampMask = SampleTexture(RampSelectionMask, UV).r;
#else
    xsRampMask = 0.0;
#endif
#ifdef THICKNESS_MAP
    xsThickness = SampleTexture(ThicknessMap, XSUV(_UVSetThickness) * _ThicknessMap_ST.xy + _ThicknessMap_ST.zw).r;
#else
    xsThickness = 1.0;
#endif
#ifdef OCCLUSION_MAP
    float occlusionSample = SampleTexture(OcclusionMap, XSUV(_UVSetOcclusion) * _OcclusionMap_ST.xy + _OcclusionMap_ST.zw).r;
    xsOcclusion = mix(_OcclusionColor.rgb, vec3(1.0), occlusionSample);
#else
    xsOcclusion = vec3(1.0);
#endif

    // unity bends all lights towards the ambient light (calcLightDir)
    vec3 ambientDirection = renderite_ambient_direction;
#ifdef VERTEXLIGHT_ON
    ambientDirection *= 2.0; // unity adds it twice
#endif
    xsAmbientDirection = (VIEW_MATRIX * vec4(ambientDirection, 0.0)).xyz;
    vec3 mainLight = ambientDirection + renderite_main_light.xyz;
    if (length(mainLight) < 0.1 && renderite_main_light.w == 0.0) mainLight = UnitySpace(vec3(1.0));
    // the ramp of the main light, not including its shadow. it also darkens reflections and the matcap for rough surfaces
    vec3 mainDirection = (VIEW_MATRIX * vec4(normalize(mainLight), 0.0)).xyz;
    float mainNdl = dot(NORMAL, mainDirection);
    vec3 mainRamp = SampleTextureLod(Ramp, vec2(mainNdl * 0.5 + 0.5, xsRampMask), 0.0).rgb;
    vec3 ambientRamp = mix(vec3(1.0), mainRamp, xsRoughness);
    // without a directional light, unity uses 60% of the ambient light as the main light (calcLightCol)
    vec3 ambientDiffuse = renderite_main_light.w == 0.0 ? 0.4 + 0.6 * mainRamp : vec3(1.0);
    float ambientShare = renderite_main_light.w == 0.0 ? 0.4 : 1.0;
    ambientDiffuse *= XSShadowRim(mainNdl, abs(dot(NORMAL, VIEW)), renderite_ambient_color * ambientShare, xsDiffuseColor);

    xsMatcap = vec3(0.0);
#ifdef MATCAP
    // no PBR reflections in matcap mode: godot gets a non reflective surface, with the diffuse already darkened
    METALLIC = 0.0;
    SPECULAR = 0.0;
    vec3 worldView = UnitySpace((INV_VIEW_MATRIX * vec4(VIEW, 0.0)).xyz);
    vec3 worldNormal = UnitySpace((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
    vec2 matcapUv = XSMatcapSample(vec3(0.0, 1.0, 0.0), normalize(worldView), normalize(worldNormal));
    // UNITY_SPECCUBE_LOD_STEPS = 6
    xsMatcap = SampleTextureLod(Matcap, matcapUv, (1.0 - xsRoughness) * 6.0).rgb * _MatcapTint.rgb;
    // the matcap is lit by the ambient light too
    ALBEDO = (xsAlbedo * ambientDiffuse + xsMatcap * ambientRamp) * xsOcclusion;
#else
    float ndv = max(abs(dot(NORMAL, VIEW)), 1e-3);
    PBSLighting lighting;
    lighting.albedo = diffuseColor;
    lighting.metallic = metallic;
    lighting.roughness = roughness;
    lighting.diffuseColor = xsAlbedo * ambientDiffuse * xsOcclusion;
    vec3 reflection = mix(vec3(1.0), mix(vec3(0.05), diffuseColor, metallic), pow(ndv, 0.05));
    PBSResolveReflection(lighting, ndv, 1.0, reflection * ambientRamp * xsOcclusion);
    ALBEDO = lighting.albedo;
    METALLIC = lighting.metallic;
    SPECULAR = lighting.specular;
#endif
    ROUGHNESS = roughness;

#ifdef EMISSION_MAP
    EMISSION = (SampleTexture(EmissionMap, XSUV(_UVSetEmission) * _EmissionMap_ST.xy + _EmissionMap_ST.zw) * _EmissionColor).rgb;
#endif

    if (renderite_main_light.w == 0.0)
        EMISSION += XSHighlights(NORMAL, VIEW, mainDirection, renderite_ambient_color * 0.6, 1.0, renderite_ambient_color * 0.4, xsDiffuseColor, xsAlbedo, xsThickness) * xsOcclusion;

#ifdef XS_OUTLINE
    if (XSIsOutline)
    {
        vec3 ol = _OutlineColor.rgb;
        if (_OutlineAlbedoTint > 0.5) ol *= diffuseColor;
        // lit outlines: ambient * color plus saturate(atten * ndl) * light color in light()
        ALBEDO = _OutlineEmissive > 0.5 ? vec3(0.0) : ol;
        EMISSION = _OutlineEmissive > 0.5 ? ol : vec3(0.0);
        METALLIC = 0.0;
        SPECULAR = 0.0;
        // the hull's back faces, godot flipped the normal for them
        NORMAL = -NORMAL;
    }
#endif

    // XSToon always uses the ambient light from above, for all normals. the bent normal is only used for the ambient light
    TANGENT = (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
    BENT_NORMAL_MAP = vec3(1.0, 0.5, 0.5);
    ApplyProbes(NORMAL, TANGENT)

    // calcAlpha
    float alpha = 1.0;
#if defined(AlphaBlend) || defined(Transparent)
    alpha = albedo.a;
#endif
#if defined(AlphaToMask) && !defined(Masked)
    // mix of dithering and alpha blend
    alpha = albedo.a - (XSCalcDither(vec2(FRAGCOORD.x, VIEWPORT_SIZE.y - FRAGCOORD.y)) * (1.0 - albedo.a) * 0.15);
#endif
#if defined(AlphaToMask) && defined(Masked)
    alpha = saturate(SampleTexture(CutoutMask, UV).r + _Cutoff);
    alpha = mix(1.0 - alpha, alpha, albedo.a);
#endif
#ifdef Dithered
    float dither = XSCalcDither(vec2(FRAGCOORD.x, VIEWPORT_SIZE.y - FRAGCOORD.y));
    if (_FadeDither > 0.5)
    {
        vec3 worldPos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
        float d = smoothstep(_FadeDitherDistance, _FadeDitherDistance + 0.02, distance(CAMERA_POSITION_WORLD, worldPos));
        clip(((1.0 - SampleTexture(CutoutMask, UV).r) + d) - dither);
    }
    else
    {
        clip(albedo.a - dither);
    }
#endif
#ifdef Cutout
    clip(albedo.a - _Cutoff);
#endif

#ifdef XS_BLEND_IGNORES_ALPHA
    ALPHA = 1.0;
#elif defined(XS_BLEND)
    ALPHA = alpha;
#elif defined(AlphaToMask)
    // without MSAA, this becomes a cutoff around 0.5
    ALPHA = alpha;
#endif
    ApplyColorMask
}

void light()
{
    // unity's light color corresponds to godot's LIGHT_COLOR / PI (godot's lambert divides by PI, unity's doesn't)
    vec3 lightCol = LIGHT_COLOR / PI;
    float attenuation = ATTENUATION;
    if (LIGHT_IS_DIRECTIONAL) attenuation = mix(attenuation, round(attenuation), _ShadowSharpness);

    // unity's direction isn't normalized for point and spot lights, so the ambient light matters less for them. that would
    // need their distance
    vec3 lightDir = LIGHT_IS_DIRECTIONAL ? normalize(LIGHT + xsAmbientDirection) : LIGHT;
    float ndl = dot(NORMAL, lightDir);

#ifdef XS_OUTLINE
    if (XSIsOutline)
    {
        if (_OutlineEmissive < 0.5) DIFFUSE_LIGHT += saturate(attenuation * ndl) * lightCol;
    }
    else // godot doesn't allow return in light()
#endif
    {
        // ramp, the main directional light (unity's base pass) also shadows the ramp coordinate
        float remapRamp = ndl * 0.5 + 0.5;
        if (LIGHT_IS_DIRECTIONAL) remapRamp *= attenuation;
        vec3 ramp = SampleTextureLod(Ramp, vec2(remapRamp, xsRampMask), 0.0).rgb;

        vec3 shadowRim = XSShadowRim(ndl, abs(dot(VIEW, NORMAL)), LIGHT_IS_DIRECTIONAL ? renderite_ambient_color : vec3(0.0), xsDiffuseColor);

        // diffuse
        vec3 diffuse = ramp * attenuation * lightCol * shadowRim;
        // not in DIFFUSE_LIGHT, godot would multiply it with ALBEDO, which is only right for the ambient light
        SPECULAR_LIGHT += diffuse * xsAlbedo * xsOcclusion;

        vec3 indirect = LIGHT_IS_DIRECTIONAL ? renderite_ambient_color : vec3(0.0);
        vec3 result = XSHighlights(NORMAL, VIEW, lightDir, lightCol, attenuation, indirect, xsDiffuseColor, xsAlbedo, xsThickness);

        // matcap, darkened by the ramp for rough surfaces
        result += xsMatcap * lightCol * attenuation * 0.5 * mix(vec3(1.0), ramp, xsRoughness);

        SPECULAR_LIGHT += result * xsOcclusion;
    }
}

#endif
