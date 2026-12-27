// Shared helpers for porting unity's Standard / StandardSpecular lighting to godot.
// Requires ResoniteIncludes.gdshaderinc to be included first.
#ifndef RESONITE_PBS
#define RESONITE_PBS

// godot's NORMAL_MAP takes a [0,1] encoded tangent space normal and rebuilds Z from XY,
// while UnpackScaleNormal returns a [-1,1] unity style normal
#define SetNormalMap(n) NORMAL_MAP = (n) * 0.5 + 0.5

// tangent space normal (unity o.Normal) to godot's view space, usable in fragment() only
#define TangentToViewNormal(n) normalize(TANGENT * (n).x + BINORMAL * (n).y + NORMAL * (n).z)

// godot space <-> unity space for positions and directions, both world and object space.
// MeshAsset and TransformHelpers flip the X axis when converting from unity, so anything compared against unity space
// uniforms (slice planes, points, directions) has to be flipped back. the conversion is its own inverse
#define UnitySpace(v) ((v) * vec3(-1.0, 1.0, 1.0))

// PBS_TRANSPARENT: the unity shader uses "alpha" in its surface pragma
// for unity's PBS lighting that means premultiplied alpha: only the diffuse part fades, reflections and emission stay.
// call it after PBSApplyLighting
#ifdef PBS_TRANSPARENT
render_mode blend_premul_alpha;
#define PBSApplyAlpha(a) \
    ALBEDO *= mix(a, 1.0, METALLIC); \
    pbsDiffuseColor *= a; \
    ALPHA = mix(a, 1.0, pbsReflectivity)
#else
#define PBSApplyAlpha(a)
#endif

// unity's linear space unity_ColorSpaceDouble, used by detail albedo maps
const float UNITY_COLOR_SPACE_DOUBLE = 4.59479380;

// Reoriented Normal Mapping, takes [-1,1] normals (from unity's triplanar shaders)
vec3 BlendRNM(vec3 n1, vec3 n2)
{
    n1.z += 1.0;
    n2.xy = -n2.xy;
    return n1 * dot(n1, n2) / n1.z - n2;
}

float PBSPerceivedBrightness(vec3 c)
{
    return sqrt(0.299 * c.r * c.r + 0.587 * c.g * c.g + 0.114 * c.b * c.b);
}

// godot has no specular workflow, so unity's StandardSpecular inputs (diffuse color + specular color) are converted to
// metallic inputs, using the same conversion as KHR_materials_pbrSpecularGlossiness -> metallic/roughness.
// specularLevel is godot's SPECULAR, used to match dielectric reflectance below the default 4%
void SpecularToMetallic(vec3 diffuse, vec3 specular, out vec3 albedo, out float metallic, out float specularLevel)
{
    const float dielectric = 0.04;
    const float epsilon = 1e-4;

    float specularStrength = max(specular.r, max(specular.g, specular.b));
    float oneMinusSpecularStrength = 1.0 - specularStrength;
    float diffuseBrightness = PBSPerceivedBrightness(diffuse);
    float specularBrightness = PBSPerceivedBrightness(specular);

    metallic = 0.0;
    if (specularBrightness >= dielectric)
    {
        float b = diffuseBrightness * oneMinusSpecularStrength / (1.0 - dielectric) + specularBrightness - 2.0 * dielectric;
        float c = dielectric - specularBrightness;
        float d = max(b * b - 4.0 * dielectric * c, 0.0);
        metallic = clamp((-b + sqrt(d)) / (2.0 * dielectric), 0.0, 1.0);
    }

    vec3 fromDiffuse = diffuse * oneMinusSpecularStrength / (1.0 - dielectric) / max(1.0 - metallic, epsilon);
    vec3 fromSpecular = (specular - dielectric * (1.0 - metallic)) / max(metallic, epsilon);
    albedo = clamp(mix(fromDiffuse, fromSpecular, metallic * metallic), 0.0, 1.0);

    // godot dielectric f0 = 0.16 * SPECULAR^2, 0.5 = 4%
    specularLevel = metallic > 0.0 ? 0.5 : clamp(sqrt(specularStrength / 0.16), 0.0, 1.0);
}

struct PBSLighting
{
    vec3 albedo;
    float metallic;
    float roughness;
    float specular;
    vec3 specularColor;
    vec3 diffuseColor; // already reduced by the reflectivity
    float reflectivity; // unity's 1 - oneMinusReflectivity
};

// surface: metallic setup = (metallic, unused, unused, smoothness), specular setup (PBS_SPECULAR) = (specular rgb, smoothness)
PBSLighting PBSResolveLighting(vec3 albedo, vec4 surface)
{
    PBSLighting l;
    #ifdef PBS_SPECULAR
    SpecularToMetallic(albedo, surface.rgb, l.albedo, l.metallic, l.specular);
    l.specularColor = surface.rgb;
    l.reflectivity = max(surface.r, max(surface.g, surface.b));
    #else
    l.albedo = albedo;
    l.metallic = surface.r;
    l.specular = 0.5;
    l.specularColor = mix(vec3(0.04), albedo, l.metallic);
    l.reflectivity = mix(0.04, 1.0, l.metallic);
    #endif
    l.diffuseColor = albedo * (1.0 - l.reflectivity);
    l.roughness = 1.0 - surface.a;
    return l;
}

// specular setup regardless of PBS_SPECULAR, surface = (specular rgb, smoothness)
PBSLighting PBSResolveLightingSpecular(vec3 albedo, vec4 surface)
{
    PBSLighting l;
    SpecularToMetallic(albedo, surface.rgb, l.albedo, l.metallic, l.specular);
    l.specularColor = surface.rgb;
    l.reflectivity = max(surface.r, max(surface.g, surface.b));
    l.diffuseColor = albedo * (1.0 - l.reflectivity);
    l.roughness = 1.0 - surface.a;
    return l;
}

varying vec3 pbsSpecularColor;
varying vec3 pbsDiffuseColor;
varying float pbsReflectivity;

// Reflections of the environment get much stronger at grazing angles in unity (FresnelLerp towards grazingTerm) than in
// godot. This returns the SPECULAR that makes godot's result the same as unity's.
// godot: f0 * scale + bias, using the approximation from https://www.unrealengine.com/en-US/blog/physically-based-shading-on-mobile
float PBSEnvironmentSpecular(PBSLighting l, float nv, float occlusion)
{
    float smoothness = 1.0 - l.roughness;
    float f0 = dot(l.specularColor, vec3(1.0 / 3.0));
    float grazing = clamp(smoothness + l.reflectivity, 0.0, 1.0);
    float a = l.roughness * l.roughness;
    float target = mix(f0, grazing, pow(1.0 - nv, 5.0)) / (a * a + 1.0) * occlusion;

    vec4 r = l.roughness * vec4(-1.0, -0.0275, -0.572, 0.022) + vec4(1.0, 0.0425, 1.04, -0.04);
    float a004 = min(r.x * r.x, exp2(-9.28 * nv)) * r.x + r.y;
    vec2 scaleBias = vec2(-1.04, 1.04) * a004 + r.zw;

    // the part metallic already provides stays, the rest has to come from the dielectric part
    float wanted = max((target - scaleBias.y) / scaleBias.x, 0.0);
    float dielectric = (wanted - dot(l.albedo, vec3(1.0 / 3.0)) * l.metallic) / (1.0 - l.metallic);
    return sqrt(max(dielectric, 0.0) / 0.16);
}

// Unity also applies occlusion to reflections. The metallic part of those gets weaker by lowering metallic, with an albedo
// that keeps the diffuse part the same
void PBSOccludeMetallic(inout PBSLighting l, float occlusion)
{
    float diffusePart = 1.0 - l.metallic;
    float ratio = l.metallic / diffusePart * occlusion;
    l.metallic = ratio / (1.0 + ratio);
    l.albedo *= diffusePart / (1.0 - l.metallic);
}

// PBS_LIT: the shader is lit like unity's Standard, and sets its surface with PBSApplyLighting
#ifdef PBS_LIT
// unity's BRDF1 with the actual diffuse and specular colors: metallic can't express a specular color that's tinted
// differently from the diffuse color, and SPECULAR is only meant for the environment (see above)
void light()
{
    vec3 halfway = normalize(VIEW + LIGHT);
    float nl = max(dot(NORMAL, LIGHT), 0.0);
    float nv = max(abs(dot(NORMAL, VIEW)), 1e-4);
    float nh = clamp(dot(NORMAL, halfway), 0.0, 1.0);
    float lh = clamp(dot(LIGHT, halfway), 0.0, 1.0);
    vec3 incoming = LIGHT_COLOR * ATTENUATION * nl;

    // unity's DisneyDiffuse. this is added to SPECULAR_LIGHT because godot multiplies DIFFUSE_LIGHT with ALBEDO, which only
    // approximates the diffuse color in the specular setup
    float grazing = 0.5 + 2.0 * lh * lh * ROUGHNESS - 1.0;
    float disney = (1.0 + grazing * pow(1.0 - nl, 5.0)) * (1.0 + grazing * pow(1.0 - min(nv, 1.0), 5.0));
    SPECULAR_LIGHT += incoming / PI * disney * pbsDiffuseColor;

    float a = max(ROUGHNESS * ROUGHNESS, 0.002);
    float d = (nh * a * a - nh) * nh + 1.0;
    float distribution = a * a / (PI * d * d);
    float visibility = 0.5 / max(nl * (nv * (1.0 - a) + a) + nv * (nl * (1.0 - a) + a), 1e-5);
    vec3 fresnel = pbsSpecularColor + (1.0 - pbsSpecularColor) * pow(1.0 - lh, 5.0);
    SPECULAR_LIGHT += incoming * distribution * visibility * fresnel * SPECULAR_AMOUNT;
}

#endif

// the final normal in view space. normal maps have to be set before PBSApplyLighting.
// PBS_WRITES_NORMAL: the shader writes NORMAL instead of using a normal map
#if !defined(PBS_WRITES_NORMAL) && (defined(_NORMALMAP) || defined(_PACKED_NORMALMAP) || defined(PBS_USE_NORMAL_MAP))
#define PBSFinalNormal TangentToViewNormal(NORMAL_MAP * 2.0 - 1.0)
#else
#define PBSFinalNormal NORMAL
#endif

// the shader has to set AO before PBSApplyLighting if this is enabled
#if defined(_OCCLUSION) || defined(PBS_USE_OCCLUSION)
#define PBSFinalOcclusion AO
#else
#define PBSFinalOcclusion 1.0
#endif

#define PBSApplyLighting(l) \
    l.metallic = min(l.metallic, 0.99); \
    PBSOccludeMetallic(l, PBSFinalOcclusion); \
    pbsSpecularColor = l.specularColor; pbsDiffuseColor = l.diffuseColor; pbsReflectivity = l.reflectivity; \
    ALBEDO = l.albedo; METALLIC = l.metallic; ROUGHNESS = l.roughness; \
    SPECULAR = PBSEnvironmentSpecular(l, min(abs(dot(PBSFinalNormal, VIEW)), 1.0), PBSFinalOcclusion)

// godot flips the normals of back faces, unity only does if the shader asks for it. use this for unity shaders that don't
#define PBSKeepBackFaceNormal if (!FRONT_FACING) { NORMAL = -NORMAL; }

#endif
