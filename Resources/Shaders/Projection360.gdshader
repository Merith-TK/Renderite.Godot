shader_type spatial;
render_mode unshaded;

// Port of Common/Projection360.shader
// projects an equirectangular texture (or a cubemap) along a direction: the view direction in object (_VIEW) or world
// (_WORLD_VIEW) space, the inverted normal (_NORMAL), or a perspective frustum over the UVs (_PERSPECTIVE).
// all the direction math is done in unity space, so the projection matches the unity renderer.
// NOTE: TextureManager doesn't upload cubemaps yet, so CUBEMAP / CUBEMAP_LOD sample nothing (black) for now
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"

// unity keyword sets without a "none" option, so one of each is always enabled
#if !defined(_VIEW) && !defined(_WORLD_VIEW) && !defined(_NORMAL) && !defined(_PERSPECTIVE)
#define _VIEW
#endif
#if !defined(OUTSIDE_CLIP) && !defined(OUTSIDE_COLOR) && !defined(OUTSIDE_CLAMP)
#define OUTSIDE_CLIP
#endif
#if !defined(EQUIRECTANGULAR) && !defined(CUBEMAP) && !defined(CUBEMAP_LOD)
#define EQUIRECTANGULAR
#endif

ColorTexture2D(MainTex)
STData(MainTex)
STData(RightEye)
ColorTexture2D(SecondTex)
MapTexture2DOne(TintTex)
STData(TintTex)
MapTexture2DZero(OffsetTex)
STData(OffsetTex)
MapTexture2DOne(OffsetMask)

uniform samplerCube _MainCube_Linear : source_color, filter_linear_mipmap;
uniform samplerCube _SecondCube_Linear : source_color, filter_linear_mipmap;

uniform float _TextureLerp = 0.0;
uniform float _CubeLOD = 0.0;
uniform vec4 _Tint : source_color = vec4(1.0);
uniform vec4 _FOV = vec4(6.28318530718, 3.14159265359, 0.0, 0.0);
uniform vec4 _SecondTexOffset = vec4(0.0);
uniform vec4 _OutsideColor : source_color = vec4(0.0);
uniform float _Exposure = 1.0;
uniform float _Gamma = 1.0;
uniform vec4 _Tint0 : source_color = vec4(1.0, 0.0, 0.0, 1.0);
uniform vec4 _Tint1 : source_color = vec4(0.0, 1.0, 0.0, 1.0);
uniform vec4 _OffsetMagnitude = vec4(0.1, 0.1, 0.0, 0.0);
uniform float _MaxIntensity = 4.0;
uniform vec4 _PerspectiveFOV = vec4(0.785398, 0.785398, 0.0, 0.0);
uniform vec4 _Rect = vec4(0.0, 0.0, 1.0, 1.0);
uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

const float PI = 3.14159265359;

DefineRectClip

varying vec3 projectionDir;

vec2 DirToUV(vec3 viewDir)
{
    vec2 angle = vec2(atan(viewDir.x, viewDir.z), acos(dot(viewDir, vec3(0.0, 1.0, 0.0))) - PI * 0.5);

    // remap it to normalized UV
    angle += _FOV.xy * 0.5;
    angle += _FOV.zw;
    vec2 period = vec2(PI * 2.0, PI);
    angle = fmod((angle), (period)); // fmod is a macro, keep the parentheses
    angle += period;
    angle = fmod((angle), (period));
    angle /= _FOV.xy;
    return angle;
}

vec3 RotateDir(vec3 viewDir, vec2 rotate)
{
    float s = sin(rotate.y);
    float c = cos(rotate.y);
    // mul(rot, viewDir) with unity's row major float3x3 rotations, written out
    viewDir = vec3(viewDir.x, c * viewDir.y - s * viewDir.z, s * viewDir.y + c * viewDir.z);
    s = sin(rotate.x);
    c = cos(rotate.x);
    viewDir = vec3(c * viewDir.x + s * viewDir.z, viewDir.y, -s * viewDir.x + c * viewDir.z);
    return viewDir;
}

void vertex()
{
    StartRectClip

    vec3 cameraWorld = (INV_VIEW_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    #if defined(_VIEW)
    vec3 cameraObject = (inverse(MODEL_MATRIX) * vec4(cameraWorld, 1.0)).xyz;
    projectionDir = UnitySpace(cameraObject - VERTEX);
    #elif defined(_WORLD_VIEW)
    projectionDir = UnitySpace(cameraWorld - (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
    #elif defined(_NORMAL)
    projectionDir = UnitySpace(-NORMAL);
    #else
    projectionDir = vec3(0.0, 0.0, 1.0);
    #endif
}

void fragment()
{
    DoRectClip(_Rect);

    #ifdef _PERSPECTIVE
    vec2 planePos = (UV - 0.5) * 2.0;
    planePos.y *= -1.0;
    vec2 planeDir = tan(_PerspectiveFOV.xy * 0.5) * planePos;
    vec3 viewDir = RotateDir(normalize(vec3(planeDir, 1.0)), _PerspectiveFOV.zw);
    #else
    vec3 viewDir = normalize(projectionDir);
    #endif

    #ifdef _OFFSET
    vec2 offsetUv = DirToUV(viewDir);
    vec2 offset = SampleTextureLod(OffsetTex, offsetUv * _OffsetTex_ST.xy + _OffsetTex_ST.zw, 0.0).rg;
    vec2 offsetMask = SampleTextureLod(OffsetMask, offsetUv, 0.0).rg;
    offset = (offset * 2.0 - 1.0) * offsetMask * _OffsetMagnitude.xy;
    viewDir = RotateDir(viewDir, offset);
    #endif

    bool outside = false;

    #if defined(CUBEMAP) || defined(CUBEMAP_LOD)
    viewDir *= -1.0;
    #ifdef CUBEMAP
    vec4 c = texture(_MainCube_Linear, viewDir);
    #else
    vec4 c = textureLod(_MainCube_Linear, viewDir, _CubeLOD);
    #endif
    #ifdef SECOND_TEXTURE
    #ifdef CUBEMAP
    vec4 sc = texture(_SecondCube_Linear, viewDir);
    #else
    vec4 sc = textureLod(_SecondCube_Linear, viewDir, _CubeLOD);
    #endif
    c = mix(c, sc, _TextureLerp);
    #endif

    #else
    vec2 uv = DirToUV(viewDir);
    bool outOfRange = uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0;
    #if defined(OUTSIDE_CLIP)
    if (outOfRange) { discard; }
    #elif defined(OUTSIDE_COLOR)
    outside = outOfRange;
    #else
    uv = clamp(uv, 0.0, 1.0);
    #endif

    vec4 st = _MainTex_ST;
    #ifdef _RIGHT_EYE_ST
    if (VIEW_INDEX == VIEW_RIGHT) { st = _RightEye_ST; }
    #endif
    uv = uv * st.xy + st.zw;

    vec4 c = SampleTextureLod(MainTex, uv, 0.0);
    #ifdef SECOND_TEXTURE
    vec4 sc = SampleTextureLod(SecondTex, uv + _SecondTexOffset.xy, 0.0);
    c = mix(c, sc, _TextureLerp);
    #endif

    #if defined(TINT_TEX_DIRECT)
    c *= SampleTextureLod(TintTex, uv, 0.0);
    #elif defined(TINT_TEX_LERP)
    // note: unity uses _TintTex_ST.wz as the offset here
    float tintLerp = SampleTextureLod(TintTex, uv * _TintTex_ST.xy + _TintTex_ST.wz, 0.0).r;
    c *= mix(_Tint0, _Tint1, tintLerp);
    #endif
    #endif

    // fade out right in front of the camera
    float fade = clamp(clamp(FragmentDepth - 0.05, 0.0, 0.1) * 10.0, 0.0, 1.0);
    vec4 tint = _Tint;
    tint.a *= fade;
    c = vec4(pow(c.rgb, vec3(_Gamma)) * _Exposure, c.a) * tint;

    #ifdef _CLAMP_INTENSITY
    float m = max(c.r, max(c.g, c.b));
    if (m > _MaxIntensity) { c.rgb *= _MaxIntensity / m; }
    #endif

    // OUTSIDE_COLOR returns the color as is in unity, skipping tint, gamma and exposure
    if (outside) { c = _OutsideColor; }

    ALBEDO = c.rgb;
    SetAlpha(c.a);
    ApplyColorMask
}
