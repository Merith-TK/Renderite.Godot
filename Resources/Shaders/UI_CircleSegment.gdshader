shader_type spatial;
// Port of UI/UI_CircleSegment.shader. The segment parameters come from vertex data:
// fill color = COLOR, border color = TANGENT, (angle offset, angle length) = UV1, (radius start, radius end) = UV2,
// (border size, corner radius) = UV3
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _FillTint : source_color = vec4(1.0);
uniform vec4 _OutlineTint : source_color = vec4(1.0);
uniform vec4 _OverlayTint : source_color = vec4(1.0, 1.0, 1.0, 0.5);
uniform vec4 _Rect = vec4(0.0, 0.0, 1.0, 1.0);

#ifdef OVERLAY
uniform sampler2D _CircleSegmentSceneDepth : hint_depth_texture, filter_nearest;
#endif

DefineRectClip

varying vec2 segmentUv;
varying vec4 borderColor;
varying vec2 angleData;
varying vec2 radiusData;
varying vec2 extraData;

float angle_compensation(float angleLength)
{
    return PI + angleLength * -0.5;
}

void vertex()
{
    StartRectClip

    float angleDif = UV2.x - angle_compensation(UV2.y);
    // unity's float2x2(c, -s, s, c) is row major
    segmentUv = vec2(cos(angleDif) * UV.x - sin(angleDif) * UV.y, sin(angleDif) * UV.x + cos(angleDif) * UV.y);

    borderColor = UnityRawTangent;
    angleData = UV2;
    radiusData = UnityUV2;
    extraData = UnityUV3;
}

float compute_strength(float angleDist, float radiusDist, float cornerRadius)
{
    float dist;
    if (angleDist < cornerRadius && radiusDist < cornerRadius)
    {
        vec2 xy = vec2(cornerRadius - radiusDist, cornerRadius - angleDist);
        dist = cornerRadius - length(xy);
    }
    else dist = min(angleDist, radiusDist);

    float width = fwidth(dist);
    // unity divides by zero when the distance doesn't change across the pixel
    return saturate(dist / max(width, 1e-8));
}

void fragment()
{
    ApplyDepthOffset
    DoRectClip(_Rect);

    float angleLength = angleData.y;
    float borderSizeRaw = extraData.x;

    // compute the angle from the center
    float angle = atan(-segmentUv.y, segmentUv.x) + PI;
    float radius = length(segmentUv);

    angle -= angle_compensation(angleLength);

    float angleEnd = angleLength - angle;
    float angleDist = min(angle, angleEnd) * radius;

    float radiusFromDist = radius - radiusData.x;
    float radiusToDist = radiusData.y - radius;
    float radiusDist = min(radiusFromDist, radiusToDist);

    float remainingAngleLength = (PI * 2.0 - angleLength) * radiusData.x;
    float cornerRadius = min(extraData.y, remainingAngleLength);
    float borderSize = min(borderSizeRaw, remainingAngleLength);

    angleDist += max(0.0, borderSizeRaw - borderSize);

    float borderLerp = compute_strength(angleDist, radiusDist, cornerRadius);
    float fillLerp = compute_strength(angleDist - borderSize, radiusDist - borderSizeRaw, cornerRadius);

    if (borderLerp <= 0.0) discard;

    vec4 borderC = borderColor * _OutlineTint;
    borderC.a *= borderLerp;

    vec4 c = mix(borderC, COLOR * _FillTint, fillLerp);

#ifdef OVERLAY
    if (FragmentDepth > SceneLinearDepth(_CircleSegmentSceneDepth)) c *= _OverlayTint;
#endif

    ALBEDO = c.rgb;
    SetAlpha(c.a);
    ApplyColorMask
}
