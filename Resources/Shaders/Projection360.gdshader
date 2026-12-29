shader_type spatial;
render_mode unshaded;

// Port of Common/Projection360.shader
// projects an equirectangular texture (or a cubemap) along a direction: the view direction in object (_VIEW) or world
// (_WORLD_VIEW) space, the inverted normal (_NORMAL), or a perspective frustum over the UVs (_PERSPECTIVE).
// all the direction math is done in unity space, so the projection matches the unity renderer.
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

#include "res://Resources/ShaderIncs/ResoniteProjection360.gdshaderinc"

DefineRectClip

varying vec3 projectionDir;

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
    ApplyDepthOffset
    DoRectClip(_Rect);

    #ifdef _PERSPECTIVE
    vec2 planePos = (UV - 0.5) * 2.0;
    planePos.y *= -1.0;
    vec2 planeDir = tan(_PerspectiveFOV.xy * 0.5) * planePos;
    vec3 viewDir = RotateDir(normalize(vec3(planeDir, 1.0)), _PerspectiveFOV.zw);
    #else
    vec3 viewDir = normalize(projectionDir);
    #endif

    // fade out right in front of the camera
    float fade = clamp(clamp(FragmentDepth - 0.05, 0.0, 0.1) * 10.0, 0.0, 1.0);
    bool clipped;
    vec4 c = ProjectDirection(viewDir, fade, VIEW_INDEX == VIEW_RIGHT, clipped);
    if (clipped) { discard; }

    ALBEDO = c.rgb;
    SetAlpha(c.a);
    ApplyColorMask
}
