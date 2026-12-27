shader_type sky;
// Port of Skybox/ProceduralSkybox.shader ("ProceduralSky", unity's built in procedural skybox with a sun direction
// property instead of the main light). Keywords: _SUNDISK_NONE, _SUNDISK_SIMPLE, _SUNDISK_HIGH_QUALITY (default).
// This is a sky shader, RendererManager puts the active render space's skybox material on the WorldEnvironment's sky.
// Unity computes the scattering per vertex of its skybox mesh and interpolates it, this does it per pixel (same formulas) except around the horizon

uniform float _SunSize = 0.04;
uniform vec4 _SunDirection = vec4(0.577, 0.577, 0.577, 0.0);
uniform vec4 _SunColor : source_color = vec4(1.0);
uniform float _AtmosphereThickness = 1.0;
uniform vec4 _SkyTint : source_color = vec4(0.5, 0.5, 0.5, 1.0);
uniform vec4 _GroundColor : source_color = vec4(0.369, 0.349, 0.341, 1.0);
uniform float _Exposure = 1.3;

#define SKYBOX_SUNDISK_NONE 0
#define SKYBOX_SUNDISK_SIMPLE 1
#define SKYBOX_SUNDISK_HQ 2

#if defined(_SUNDISK_NONE)
#define SKYBOX_SUNDISK SKYBOX_SUNDISK_NONE
#elif defined(_SUNDISK_SIMPLE)
#define SKYBOX_SUNDISK SKYBOX_SUNDISK_SIMPLE
#else
#define SKYBOX_SUNDISK SKYBOX_SUNDISK_HQ
#endif

// RGB wavelengths
const vec3 kDefaultScatteringWavelength = vec3(0.65, 0.57, 0.475);
const vec3 kVariableRangeForScatteringWavelength = vec3(0.15, 0.15, 0.15);

const float kOuterRadius = 1.025;
const float kOuterRadius2 = 1.025 * 1.025;
const float kInnerRadius = 1.0;
const float kInnerRadius2 = 1.0;
const float kCameraHeight = 0.0001;

#define kRAYLEIGH (mix(0.0, 0.0025, pow(_AtmosphereThickness, 2.5)))
const float kMIE = 0.0010;
const float kSUN_BRIGHTNESS = 20.0;
const float kMAX_SCATTER = 50.0;

const float kSunScale = 400.0 * 20.0;
const float kKmESun = 0.0010 * 20.0;
const float kKm4PI = 0.0010 * 4.0 * 3.14159265;
const float kScale = 1.0 / (1.025 - 1.0);
const float kScaleDepth = 0.25;
const float kScaleOverScaleDepth = (1.0 / (1.025 - 1.0)) / 0.25;
const float kSamples = 2.0;

const float MIE_G = -0.990;
const float MIE_G2 = 0.9801;
const float SKY_GROUND_THRESHOLD = 0.02;

float getRayleighPhase(vec3 light, vec3 ray)
{
    float eyeCos = dot(light, ray);
    return 0.75 + 0.75 * eyeCos * eyeCos;
}

float scale(float inCos)
{
    float x = 1.0 - inCos;
    return 0.25 * exp(-0.00287 + x * (0.459 + x * (3.83 + x * (-6.80 + x * 5.25))));
}

float getMiePhase(float eyeCos, float eyeCos2)
{
    float temp = 1.0 + MIE_G2 - 2.0 * MIE_G * eyeCos;
    temp = pow(temp, pow(_SunSize, 0.65) * 10.0);
    temp = max(temp, 1.0e-4); // prevent division by zero
    temp = 1.5 * ((1.0 - MIE_G2) / (2.0 + MIE_G2)) * (1.0 + eyeCos2) / temp;
    return temp;
}

float calcSunSpot(vec3 sun, vec3 ray)
{
    vec3 delta = sun - ray;
    float dist = length(delta);
    float spot = 1.0 - smoothstep(0.0, _SunSize, dist);
    return kSunScale * spot * spot;
}

// the light scattered in (cIn) and let through (cOut) along a view direction
void Scatter(vec3 eyeRay, vec3 sunDirection, out vec3 cIn, out vec3 cOut)
{
    // unity's linear color space: COLOR_2_GAMMA converts the tint back to gamma
    vec3 kSkyTintInGammaSpace = pow(_SkyTint.rgb, vec3(1.0 / 2.2));
    vec3 kScatteringWavelength = mix(
        kDefaultScatteringWavelength - kVariableRangeForScatteringWavelength,
        kDefaultScatteringWavelength + kVariableRangeForScatteringWavelength,
        vec3(1.0) - kSkyTintInGammaSpace);
    vec3 kInvWavelength = 1.0 / pow(kScatteringWavelength, vec3(4.0));

    float kKrESun = kRAYLEIGH * kSUN_BRIGHTNESS;
    float kKr4PI = kRAYLEIGH * 4.0 * 3.14159265;

    vec3 cameraPos = vec3(0.0, kInnerRadius + kCameraHeight, 0.0);

    float far = 0.0;

    if (eyeRay.y >= 0.0)
    {
        // sky
        far = sqrt(kOuterRadius2 + kInnerRadius2 * eyeRay.y * eyeRay.y - kInnerRadius2) - kInnerRadius * eyeRay.y;

        float height = kInnerRadius + kCameraHeight;
        float depth = exp(kScaleOverScaleDepth * (-kCameraHeight));
        float startAngle = dot(eyeRay, cameraPos) / height;
        float startOffset = depth * scale(startAngle);

        float sampleLength = far / kSamples;
        float scaledLength = sampleLength * kScale;
        vec3 sampleRay = eyeRay * sampleLength;
        vec3 samplePoint = cameraPos + sampleRay * 0.5;

        vec3 frontColor = vec3(0.0);
        for (int i = 0; i < 2; i++)
        {
            float sampleHeight = length(samplePoint);
            float sampleDepth = exp(kScaleOverScaleDepth * (kInnerRadius - sampleHeight));
            float lightAngle = dot(sunDirection, samplePoint) / sampleHeight;
            float cameraAngle = dot(eyeRay, samplePoint) / sampleHeight;
            float scatter = (startOffset + sampleDepth * (scale(lightAngle) - scale(cameraAngle)));
            vec3 attenuate = exp(-clamp(scatter, 0.0, kMAX_SCATTER) * (kInvWavelength * kKr4PI + kKm4PI));

            frontColor += attenuate * (sampleDepth * scaledLength);
            samplePoint += sampleRay;
        }

        cIn = frontColor * (kInvWavelength * kKrESun);
        cOut = frontColor * kKmESun;
    }
    else
    {
        // ground
        far = (-kCameraHeight) / (min(-0.001, eyeRay.y));

        vec3 pos = cameraPos + far * eyeRay;

        float depth = exp((-kCameraHeight) * (1.0 / kScaleDepth));
        float cameraAngle = dot(-eyeRay, pos);
        float lightAngle = dot(sunDirection, pos);
        float cameraScale = scale(cameraAngle);
        float lightScale = scale(lightAngle);
        float cameraOffset = depth * cameraScale;
        float temp = (lightScale + cameraScale);

        float sampleLength = far / kSamples;
        float scaledLength = sampleLength * kScale;
        vec3 sampleRay = eyeRay * sampleLength;
        vec3 samplePoint = cameraPos + sampleRay * 0.5;

        // unity only takes one sample here
        float sampleHeight = length(samplePoint);
        float sampleDepth = exp(kScaleOverScaleDepth * (kInnerRadius - sampleHeight));
        float scatter = sampleDepth * temp - cameraOffset;
        vec3 attenuate = exp(-clamp(scatter, 0.0, kMAX_SCATTER) * (kInvWavelength * kKr4PI + kKm4PI));
        vec3 frontColor = attenuate * (sampleDepth * scaledLength);

        cIn = frontColor * (kInvWavelength * kKrESun + kKmESun);
        cOut = clamp(attenuate, 0.0, 1.0);
    }
}

// how far below the horizon unity's skybox mesh has its next row of vertices
const float HORIZON_ROW = 0.05;

void sky()
{
    vec3 sunDirection = _SunDirection.xyz;

    // unity space direction (godot's world is mirrored on x)
    vec3 eyeRay = normalize(EYEDIR * vec3(-1.0, 1.0, 1.0));

    // unity computes this per vertex, so colors blend from the horizon to the row below it instead of changing abruptly
    vec3 cIn, cOut;
    if (eyeRay.y < 0.0 && eyeRay.y > -HORIZON_ROW)
    {
        vec3 horizonIn, horizonOut;
        Scatter(normalize(vec3(eyeRay.x, 0.0, eyeRay.z)), sunDirection, horizonIn, horizonOut);
        Scatter(normalize(vec3(eyeRay.x, -HORIZON_ROW, eyeRay.z)), sunDirection, cIn, cOut);
        cIn = mix(horizonIn, cIn, -eyeRay.y / HORIZON_ROW);
        cOut = mix(horizonOut, cOut, -eyeRay.y / HORIZON_ROW);
    }
    else Scatter(eyeRay, sunDirection, cIn, cOut);

    vec3 groundColor = _Exposure * (cIn + _GroundColor.rgb * cOut);
    vec3 skyColor = _Exposure * (cIn * getRayleighPhase(sunDirection, -eyeRay));

    // unity's fragment shader works with the negated ray
    vec3 ray = -eyeRay;
    float y = ray.y / SKY_GROUND_THRESHOLD;

    vec3 col = mix(skyColor, groundColor, clamp(y, 0.0, 1.0));

#if SKYBOX_SUNDISK != SKYBOX_SUNDISK_NONE
    vec3 sunColor = _Exposure * (cOut * _SunColor.rgb);
    if (y < 0.0)
    {
#if SKYBOX_SUNDISK == SKYBOX_SUNDISK_SIMPLE
        float mie = calcSunSpot(sunDirection, -ray);
#else
        float eyeCos = dot(sunDirection, ray);
        float eyeCos2 = eyeCos * eyeCos;
        float mie = getMiePhase(eyeCos, eyeCos2);
#endif
        col += mie * sunColor;
    }
#endif

    COLOR = col;
}
