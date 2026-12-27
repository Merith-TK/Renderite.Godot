// Port of FurFX's includes (FurFX.cginc, FurFXAdvanced.cginc, FurFX Pixel.cginc, FurFX 30.cginc, FurFX BrandNew.cginc).
//
// FurFX renders shell fur: the mesh is drawn once per layer, pushed out along the normal by FUR_MULTIPLIER (0 = the skin,
// 1 = the tips). Unity has one pass per layer, each compiled with its own FUR_MULTIPLIER. Here the shader declares its
// layers with "// RENDERITE_PASSES _FurMultiplier ..." and MaterialInstance draws one chained godot material per layer,
// with _FurMultiplier set to that layer's value. The 0 layer is the skin pass (unity's fragBase / surfBase).
//
// Lighting: unity's 1.0 shaders light per vertex (main directional light, ambient, and some vertex lights in Advanced),
// the 2.0 / 3.0 ones are BlinnPhong surface shaders. Here every light is done per pixel in light(), and godot does the
// ambient of the surface shaders. Cubemap reflections (_Cube) sample nothing until cubemaps are uploaded.
//
// Define before including, one of:
// - FUR_BASIC: FurFX Basic (1.0)
// - FUR_ADVANCED: FurFX Advanced (1.0, adds rim light and reflections)
// - FUR_SELFSHADOW: FurFX SelfShadow (1.0 Advanced plus receiving shadows, _ShadowStrength), FUR_NOBLEND for NoBlend
// - FUR_SURFACE_30: FurFX 3.0, FUR_SURFACE_20: FurFX 2.0
#ifndef RESONITE_FUR
#define RESONITE_FUR

#if defined(FUR_SURFACE_30) || defined(FUR_SURFACE_20)
#define FUR_SURFACE
#endif
#if defined(FUR_SELFSHADOW)
#define FUR_ADVANCED
#endif

#if defined(FUR_SURFACE) || defined(FUR_SELFSHADOW)
// alpha tested, receives shadows
render_mode depth_draw_always;
#else
// unity's vertex lighting doesn't receive shadows
render_mode depth_draw_always, shadows_disabled;
#endif
#ifndef FUR_SURFACE
// the 1.0 shaders only add unity's flat ambient color, which is black in Resonite
render_mode ambient_light_disabled;
#endif

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

uniform float _FurMultiplier = 0.0;

uniform vec4 _Color : source_color = vec4(1.0);
uniform vec4 _SpecColor : source_color = vec4(1.0);
uniform float _Shininess = 8.0;
uniform float _FurLength = 0.05;
ColorTexture2DWhite(MainTex)
STData(MainTex)
ColorTexture2DWhite(NoiseTex)
STData(NoiseTex)
uniform float _Cutoff = 0.0001;
uniform float _EdgeFade = 0.15;
uniform float _HairHardness = 1.0;
uniform float _HairThinness = 2.0;
uniform float _HairShading = 0.25;
uniform float _HairColoring = 0.1;
uniform float _SkinAlpha = 0.5;
uniform vec4 _ForceGlobal = vec4(0.0);
uniform vec4 _ForceLocal = vec4(0.0);

#if defined(FUR_ADVANCED) || defined(FUR_SURFACE)
uniform vec4 _RimColor : source_color = vec4(0.0);
uniform float _RimPower = 4.0;
uniform float _Reflection = 0.0;
uniform samplerCube _Cube_Linear : source_color, hint_default_black, filter_linear_mipmap;
#endif
#ifdef FUR_SELFSHADOW
uniform float _ShadowStrength = 1.0;
#endif
#ifdef FUR_SURFACE
uniform vec4 _BonusAmbient : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform float _Gloss = 1.0;
NormalTexture2D(BumpMap)
STData(BumpMap)
uniform vec4 _ReflColor : source_color = vec4(1.0);
uniform float _ReflMinLevel = 0.0;
#endif

varying vec2 furMainUv;
varying vec2 furNoiseUv;
varying vec2 furShadowUv;
// fragment -> light: the unlit fur color (1.0 multiplies the specular by it), and the specular gloss (surface)
varying vec3 furColor;
varying float furGloss;

#define FurIsSkin (_FurMultiplier == 0.0)

void vertex()
{
    float m = _FurMultiplier;
    furMainUv = UV * _MainTex_ST.xy + _MainTex_ST.zw;
    furNoiseUv = UV * _NoiseTex_ST.xy + _NoiseTex_ST.zw;
    // unity's UNITY_MATRIX_TEXTURE1 is identity. the normal's z is the same in unity's (mirrored) object space
    float znormal = 1.0 - NORMAL.z;
    furShadowUv = UV + znormal * 0.0011 * m;

    vec3 p = VERTEX + NORMAL * _FurLength * m * _HairHardness;
    // unity adds the global force transformed into object space, and (oddly) the local force times the projection matrix.
    // both are unity space, converted with UnitySpace
    vec4 forceGlobal = clamp(_ForceGlobal, -1.0, 1.0);
    vec3 globalForce = (inverse(MODEL_MATRIX) * vec4(UnitySpace(forceGlobal.xyz), forceGlobal.w)).xyz;
    vec3 localForce = UnitySpace((PROJECTION_MATRIX * clamp(_ForceLocal, -1.0, 1.0)).xyz);
    p += (globalForce + localForce) * m * m * _FurLength;
    VERTEX = p;
}

void fragment()
{
    float m = _FurMultiplier;
    // nothing reflective except what the shader adds itself
    METALLIC = 0.0;
    ROUGHNESS = 1.0;
    SPECULAR = 0.0;
    furGloss = 1.0;

#ifndef FUR_SURFACE
    vec4 o = SampleTexture(MainTex, furMainUv);
    float alpha = 1.0;

    if (!FurIsSkin)
    {
        vec4 shadowcol = SampleTexture(NoiseTex, furShadowUv * _HairThinness);
        vec3 noise = SampleTexture(NoiseTex, furNoiseUv * _HairThinness).rgb;

        if (m > max(o.a, _SkinAlpha)) discard;

        o.rgb -= shadowcol.rgb * _HairColoring;
        o.rgb -= pow(1.0 - m, 4.0) * _HairShading;

#ifdef FUR_SELFSHADOW
        o.rgb = clamp(o.rgb, 0.0, 1.0);
        alpha = clamp(noise.r * max(o.a, _SkinAlpha) - (m * m) * _EdgeFade, 0.0, 1.0);
        if (alpha - _Cutoff < 0.0) discard;
#else
        // unity assigns the float3 noise to a float, which takes .r
        alpha = clamp(noise.r - (m * m) * _EdgeFade, 0.0, 1.0);
#endif

#ifdef FUR_ADVANCED
        vec3 n = normalize(NORMAL);
        float rim = 1.0 - saturate(dot(normalize(VIEW), n));
        EMISSION = _RimColor.rgb * pow(rim, _RimPower) * 2.0;
        vec3 reflectDir = UnitySpace((INV_VIEW_MATRIX * vec4(reflect(-VIEW, n), 0.0)).xyz);
        EMISSION += texture(_Cube_Linear, reflectDir).rgb * _Reflection * alpha;
#endif
    }

    // unity multiplies by (ambient * color + diffuse * color + specular) * 2: the ambient and diffuse parts come from
    // godot's ambient and DIFFUSE_LIGHT times ALBEDO, the specular part from light() with furColor
    furColor = o.rgb * 2.0;
    ALBEDO = furColor * _Color.rgb;
#ifndef FUR_NOBLEND
    ALPHA = alpha;
#endif

#else // FUR_SURFACE
    vec4 tex = SampleTexture(MainTex, furMainUv);
    vec3 albedo;
    float alpha = 1.0;
    if (FurIsSkin)
    {
        albedo = tex.rgb * _Color.rgb;
        furGloss = _Gloss;
        vec2 bumpUv = UV * _BumpMap_ST.xy + _BumpMap_ST.zw;
        SetNormalMap(UnpackScaleNormal(SampleTexture(BumpMap, bumpUv), 1.0));
    }
    else
    {
        if (m > max(tex.a, _SkinAlpha)) discard;

        vec3 noise = SampleTexture(NoiseTex, furMainUv * _HairThinness).rgb;

        albedo = tex.rgb * _Color.rgb;
        furGloss = _Gloss * noise.r;
        alpha = noise.r;

        // o.Normal isn't written, so the tangent space normal is (0, 0, 1)
        vec3 n = normalize(NORMAL);
        float rim = 1.0 - saturate(dot(normalize(VIEW), n));
        EMISSION = _RimColor.rgb * pow(rim, _RimPower);

        vec3 reflectDir = UnitySpace((INV_VIEW_MATRIX * vec4(reflect(-VIEW, n), 0.0)).xyz);
        vec4 reflTex = texture(_Cube_Linear, reflectDir) * _ReflColor;
        reflTex = mix(vec4(0.0), reflTex, max(m, _ReflMinLevel));
        albedo += reflTex.rgb * _Reflection * noise.r;

        // hlsl's (0.1, 0.1) is the comma operator, so this is just + 0.1
        vec3 shadow = SampleTexture(NoiseTex, furMainUv * _HairThinness + 0.1).rgb;
        albedo += ((shadow * 2.0) - 1.0) * 0.5 * tex.rgb * _HairColoring;

#ifdef FUR_SURFACE_30
        albedo -= (1.0 - m) * _HairShading * tex.rgb;
#else
        albedo -= m * _HairShading * tex.rgb * 2.0;
#endif
    }
    albedo += _BonusAmbient.rgb;

    // alphatest:_Cutoff
    if (alpha - _Cutoff < 0.0) discard;

    furColor = vec3(1.0);
    ALBEDO = albedo;
#endif
}

void light()
{
    // unity's light color corresponds to godot's LIGHT_COLOR / PI (godot's lambert divides by PI, unity's doesn't)
    float attenuation = ATTENUATION;
#ifdef FUR_SELFSHADOW
    // unity lerps towards the flat ambient color by the shadow, limited by _ShadowStrength
    if (LIGHT_IS_DIRECTIONAL) attenuation = max(attenuation, 1.0 - _ShadowStrength);
#endif
    vec3 lightColor = LIGHT_COLOR * attenuation / PI;
    float nl = dot(NORMAL, LIGHT);

#ifndef FUR_SURFACE
    DIFFUSE_LIGHT += lightColor * max(0.0, nl);
    if (nl >= 0.0)
        SPECULAR_LIGHT += lightColor * _SpecColor.rgb * pow(max(0.0, dot(reflect(-LIGHT, NORMAL), VIEW)), _Shininess) * furColor;
#else
    // unity's legacy BlinnPhong
    DIFFUSE_LIGHT += lightColor * max(0.0, nl);
    float nh = max(0.0, dot(NORMAL, normalize(LIGHT + VIEW)));
    SPECULAR_LIGHT += lightColor * _SpecColor.rgb * pow(nh, _Shininess * 128.0) * furGloss;
#endif
}

#endif
