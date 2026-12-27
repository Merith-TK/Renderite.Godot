shader_type spatial;
// Port of Special/LegacyCircleSegment.shader ("Legacy/CircleSegment"). Unity hardcodes Blend SrcAlpha OneMinusSrcAlpha,
// ZWrite Off, Cull Off. All the segment parameters come from vertex data:
// fill color = COLOR, border color = TANGENT, (angle offset, angle length) = UV1, (radius start, radius end) = UV2,
// border size = UV3.x
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

varying vec2 segmentUv;
varying vec4 borderColor;
varying vec2 angleData;
varying vec2 radiusData;
varying vec2 extraData;

float positive(float val)
{
    return val < 0.0 ? 0.0 : val;
}

void vertex()
{
    float angleDif = UV2.x;
    // unity's float2x2(c, -s, s, c) is row major
    segmentUv = vec2(cos(angleDif) * UV.x - sin(angleDif) * UV.y, sin(angleDif) * UV.x + cos(angleDif) * UV.y);

    borderColor = UnityRawTangent;
    angleData = UV2;
    radiusData = UnityUV2;
    extraData = UnityUV3;
}

void fragment()
{
    float angleLength = angleData.y;
    float borderSize = extraData.x;

    // compute the angle from the center
    float angle = atan(-segmentUv.y, segmentUv.x) + PI;
    float radius = length(segmentUv);

    float angularBorderSize = borderSize / radius;

    float angleEnd = angleLength - angle;
    float overflow = positive((angleLength + angularBorderSize) - PI * 2.0);

    float angleDist = positive(min(angle + overflow, angleEnd + overflow));

    float radiusFromDist = radius - radiusData.x;
    float radiusToDist = radiusData.y - radius;

    float radiusDist = positive(min(radiusFromDist, radiusToDist));

    float dist = min(radiusDist, angleDist);

    vec4 c;
    if (dist <= 0.0) c = vec4(0.0);
    else if (radiusDist < borderSize || angleDist < angularBorderSize) c = borderColor;
    else c = COLOR;

    ALBEDO = c.rgb;
    ALPHA = c.a;
}
