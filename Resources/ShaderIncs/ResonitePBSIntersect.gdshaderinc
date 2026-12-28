// Shared implementation of PBSIntersect and PBSIntersectSpecular (both transparent in unity).
// Define PBS_SPECULAR before including.
//
// Tints the surface where it's close to (intersecting) other geometry, using the scene depth.

#define PBS_TRANSPARENT
#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform sampler2D _IntersectSceneDepth : hint_depth_texture, filter_nearest;

uniform vec4 _IntersectColor : source_color = vec4(1.0);
uniform vec4 _IntersectEmissionColor : source_color = vec4(1.0, 0.0, 0.0, 1.0);
uniform float _BeginTransitionStart = 0.0;
uniform float _BeginTransitionEnd = 0.0;
uniform float _EndTransitionStart = 0.1;
uniform float _EndTransitionEnd = 0.1;

void fragment()
{
    ApplyDepthOffset
    float sceneZ = SceneLinearDepth(_IntersectSceneDepth);
    float partZ = FragmentDepth;
    float diff = sceneZ - partZ;

    float intersectLerp;
    if (diff < _EndTransitionStart)
        intersectLerp = (diff - _BeginTransitionStart) / (_BeginTransitionEnd - _BeginTransitionStart);
    else
        intersectLerp = (_EndTransitionEnd - diff) / (_EndTransitionEnd - _EndTransitionStart);
    intersectLerp = clamp(intersectLerp, 0.0, 1.0);

    vec2 uv = PBSMainUV(UV);

    PBSSurface s;
    s.color = mix(_Color, _IntersectColor, intersectLerp);
    #ifdef _ALBEDOTEX
    s.color *= SampleTexture(MainTex, uv);
    #endif

    s.normal = PBSNormal(uv);
    s.occlusion = PBSOcclusion(uv);
    s.surface = PBSSurfaceParams(uv);
    s.emission = PBSEmission(uv).rgb + _IntersectEmissionColor.rgb * intersectLerp;

    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
