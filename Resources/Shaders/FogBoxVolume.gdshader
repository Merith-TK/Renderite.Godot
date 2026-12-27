shader_type spatial;
// Port of Volume/FogBoxVolume.shader ("Volume/FogBox"): fog inside the mesh's unit cube, accumulated over the distance
// the view ray travels through it (up to the scene depth). See ResoniteVolume.gdshaderinc

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteVolume.gdshaderinc"

// multi_compile defaults
#if !defined(COLOR_CONSTANT) && !defined(COLOR_VERT_GRADIENT)
#define COLOR_CONSTANT
#endif
#if !defined(OBJECT_SPACE) && !defined(WORLD_SPACE)
#define OBJECT_SPACE
#endif
#if !defined(FOG_LINEAR) && !defined(FOG_EXP) && !defined(FOG_EXP2)
#define FOG_LINEAR
#endif

uniform vec4 _BaseColor : source_color = vec4(0.0);
uniform vec4 _AccumulationColor : source_color = vec4(0.1, 0.1, 0.1, 0.1);
uniform vec4 _AccumulationColorBottom : source_color = vec4(0.1, 0.1, 0.0, 0.1);
uniform vec4 _AccumulationColorTop : source_color = vec4(0.1, 0.1, 0.1, 0.1);
uniform float _AccumulationRate = 0.1;
uniform float _GammaCurve = 2.2;
uniform float _FogStart = 0.0;
uniform float _FogEnd = 10000000.0;
uniform float _FogDensity = 0.1;

float distance_sqr(vec3 a, vec3 b)
{
    vec3 v = a - b;
    return dot(v, v);
}

void vertex()
{
    VolumeVertex
}

void fragment()
{
    float sceneZ = SceneLinearDepth(_VolumeSceneDepth);
    float partZ = FragmentDepth;

    vec3 start;
    vec3 end;
    vec3 camPos;

#ifdef OBJECT_SPACE
    camPos = volumeCamera;
    vec3 endPos = volumeOrigin;

    vec3 ndir = normalize(endPos - camPos);

    // check if the camera position is inside of the cube
    start = clamp_inside_unit_cube(camPos, ndir);

    float maxDist = distance(camPos, endPos);
    float endRatio = min(sceneZ / partZ, 1.0);

    end = camPos + ndir * maxDist * endRatio;
#else
    vec3 clampedStartPos = volumeCamera;
    vec3 ndir = normalize(volumeOrigin - clampedStartPos);
    clampedStartPos = clamp_inside_unit_cube(clampedStartPos, -ndir);

    float clampedDepth = -VolumeObjectToView(clampedStartPos).z;
    if (clampedDepth > sceneZ) discard;

    // world space, distances are the same in godot's (mirrored) world
    camPos = CAMERA_POSITION_WORLD;
    vec3 endPos = (MODEL_MATRIX * vec4(UnitySpace(volumeOrigin), 1.0)).xyz;

    ndir = normalize(endPos - camPos);

    start = camPos;
    // unity notes this gives a spherical distance rather than the actual one
    end = camPos + sceneZ * ndir;
#endif

    if (distance_sqr(camPos, end) < distance_sqr(camPos, start)) discard;

    // total distance that needs to be travelled
    float dist = distance(start, end);

#ifdef FOG_LINEAR
    dist = min(_FogEnd, dist);
    dist -= _FogStart;
    dist = max(0.0, dist);
#endif

#ifdef FOG_EXP
    dist = 1.0 - (1.0 / exp(dist * _FogDensity));
#endif

#ifdef FOG_EXP2
    float d = dist * _FogDensity;
    dist = 1.0 - (1.0 / exp(d * d));
#endif

    vec4 accColor;
#ifdef COLOR_CONSTANT
    accColor = _AccumulationColor;
#else
    // need to compute the start and end points within the cube volume
    float startY;
    float endY;
#ifdef OBJECT_SPACE
    startY = start.y;
    endY = end.y;
#else
    mat4 worldToObject = inverse(MODEL_MATRIX);
    vec3 localStart = UnitySpace((worldToObject * vec4(start, 1.0)).xyz);
    vec3 localEnd = UnitySpace((worldToObject * vec4(end, 1.0)).xyz);

    localStart = clamp_inside_unit_cube(localStart, normalize(localStart));
    localEnd = clamp_inside_unit_cube(localEnd, normalize(localEnd));

    startY = localStart.y;
    endY = localEnd.y;
#endif
    float avgY = (startY + endY) * 0.5 + 0.5;

    accColor = mix(_AccumulationColorBottom, _AccumulationColorTop, saturate(avgY));
#endif

    vec4 acc = pow(dist * _AccumulationRate, _GammaCurve) * accColor;

    vec4 resultColor = _BaseColor + acc;

#ifdef SATURATE_ALPHA
    resultColor.a = saturate(resultColor.a);
#elif defined(SATURATE_COLOR)
    resultColor = saturate(resultColor);
#endif

    ALBEDO = resultColor.rgb;
    SetAlpha(resultColor.a);
}
