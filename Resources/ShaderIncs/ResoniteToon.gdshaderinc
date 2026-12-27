// Port of ToonShading's ToonBRDF.cginc / ToonShadingModel.cginc (ToonStandard, ToonWater): a specular workflow BRDF with
// stepped diffuse (wrapped by _Transmission) and stepped Blinn-Phong style specular, plus a fresnel rim.
//
// Godot's light() replaces the direct lighting (per light, like unity's forward passes), while godot keeps doing the
// indirect lighting (ambient and reflections) from ALBEDO/METALLIC/ROUGHNESS/SPECULAR, which ToonSetSurface fills in
// with the specular -> metallic conversion. The fresnel rim doesn't depend on the light, unity adds it once per light
// pass, this adds it once (as emission).
//
// Requires ResoniteIncludes and ResonitePBS. Usage in fragment(): ToonSetSurface(albedo, specular, smoothness, normal)
// with a [-1, 1] tangent space normal, then add ToonFresnel(...) to EMISSION
#ifndef RESONITE_TOON
#define RESONITE_TOON

uniform float _Fresnel = 1.0;
uniform vec4 _FresnelTint : source_color = vec4(1.0);
uniform float _FresnelStrength = 0.2;
uniform float _FresnelPower = 0.5;
uniform float _FresnelDiffCont = 0.5;
uniform float _Transmission = 0.0;

// energy conserved diffuse color, specular color and smoothness, passed to light()
varying vec3 toonDiffuse;
varying vec3 toonSpecular;
varying float toonSmoothness;

// unity's EnergyConservationBetweenDiffuseAndSpecular
vec3 ToonEnergyConservation(vec3 albedo, vec3 specColor, out float oneMinusReflectivity)
{
    oneMinusReflectivity = 1.0 - max(specColor.r, max(specColor.g, specColor.b));
    return albedo * oneMinusReflectivity;
}

// extra rimlight / fresnel effect for stylization (view and normal in the same space)
vec3 ToonFresnel(vec3 diffColor, vec3 viewDir, vec3 normal)
{
    if (_Fresnel != 1.0) return vec3(0.0);
    float rim = 1.0 - saturate(dot(normalize(viewDir), normal));
    vec3 fresnelColor = mix(vec3(0.5), diffColor, _FresnelDiffCont);
    float fresnelPower = pow(rim, 20.0 - (_FresnelPower * 20.0));
    vec3 fresnel = fresnelColor * fresnelPower;
    return ((_FresnelStrength * 5.0) * fresnel) * _FresnelTint.rgb;
}

// stands in for unity's built-in unity_NHxRoughness lookup texture (BRDF3), which has a range of 16. it's strength * (R.L)^n,
// with both fitted to the texture's contents (they don't follow RoughnessToSpecPower). rlPow4 = (R.L)^4, as unity passes it
float ToonNHxRoughness(float rlPow4, float perceptualRoughness)
{
    float r = log(max(perceptualRoughness, 0.05));
    float n = exp(((-0.3587 * r - 1.6303) * r - 4.3425) * r + 0.7992);
    float strength = exp(((-0.3852 * r - 1.7547) * r - 3.7987) * r - 1.3556);
    return min(strength * pow(clamp(rlPow4, 0.0, 1.0), n * 0.25), 16.0);
}

// direct specular, stepped
vec3 ToonDirectSpecular(vec3 specColor, float rlPow4, float smoothness, float nl)
{
    float specular = ToonNHxRoughness(rlPow4, 1.0 - smoothness);
    float specularSteps = max((1.0 - smoothness) * 4.0, 0.01);
    specular = round(specular * specularSteps) / specularSteps;
#ifdef _SPECULARHIGHLIGHTS_OFF
    specular = 0.0;
#endif
    return specular * nl * specColor;
}

// wrapped diffuse, stepped
vec3 ToonDirectDiffuse(vec3 lightDir, vec3 normal, vec3 lightColor)
{
    float diffuse = saturate((dot(normal, normalize(lightDir)) + _Transmission) / ((1.0 + _Transmission) * (1.0 + _Transmission)));
    diffuse = min((round(diffuse * 2.0) / 2.0) + _Transmission, 1.0);
    return diffuse * lightColor;
}

// fills in the light() inputs and godot's indirect lighting inputs
#define ToonSetSurface(albedo, specColor, smoothness, tangentNormal) \
{ \
    float _toonOneMinusReflectivity; \
    toonDiffuse = ToonEnergyConservation(albedo, specColor, _toonOneMinusReflectivity); \
    toonSpecular = specColor; \
    toonSmoothness = smoothness; \
    PBSLighting _toonLighting = PBSResolveLightingSpecular(albedo, vec4(specColor, smoothness)); \
    SetNormalMap(tangentNormal); \
    PBSApplyLighting(_toonLighting); \
}

// godot would dim reflections where there's little ambient light
render_mode specular_occlusion_disabled;

void light()
{
    // unity's light color corresponds to godot's LIGHT_COLOR / PI (godot's lambert divides by PI, unity's doesn't)
    vec3 lightColor = LIGHT_COLOR * ATTENUATION / PI;

    // unity passes the direction towards the camera to reflect(), so this is -R. it only goes into an even power
    vec3 reflDir = reflect(VIEW, pbsNormal);
    float nl = saturate(dot(pbsNormal, LIGHT));
    float rl = dot(reflDir, LIGHT);
    float rlPow4 = rl * rl * rl * rl;

    vec3 specular = ToonDirectSpecular(toonSpecular, rlPow4, toonSmoothness, nl);
    vec3 diffuse = ToonDirectDiffuse(LIGHT, pbsNormal, lightColor);

    // SPECULAR_LIGHT isn't multiplied by the albedo or metallic, so the whole direct term goes there
    SPECULAR_LIGHT += (toonDiffuse + specular) * diffuse;
}

#endif
