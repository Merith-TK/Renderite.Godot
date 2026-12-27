// Shared implementation of PBSDistanceLerp, PBSDistanceLerpSpecular, PBSDistanceLerpTransparent and
// PBSDistanceLerpSpecularTransparent. Define PBS_SPECULAR / PBS_TRANSPARENT before including.
//
// Displaces vertices and adds emission based on the distance to up to 16 points (_Points, unity world or local space).

#if !defined(WORLD_SPACE) && !defined(LOCAL_SPACE)
#define WORLD_SPACE
#endif

// the unity shader always defines these instead of having them as keywords
#ifndef _ALBEDOTEX
#define _ALBEDOTEX
#endif
#ifndef _EMISSIONTEX
#define _EMISSIONTEX
#endif
#ifndef _OCCLUSION
#define _OCCLUSION
#endif
#define PBS_RAW_SPECULAR_COLOR

#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _DistanceGridSize = vec4(0.0);
uniform vec4 _DistanceGridOffset = vec4(0.0);
uniform float _DisplaceDistanceFrom = 1.0;
uniform float _DisplaceDistanceTo = 0.0;
uniform float _DisplaceMagnitudeFrom = 0.0;
uniform float _DisplaceMagnitudeTo = 0.1;
uniform float _EmissionDistanceFrom = 1.0;
uniform float _EmissionDistanceTo = 0.0;
uniform vec4 _EmissionColorFrom : source_color = vec4(0.0);
uniform vec4 _EmissionColorTo : source_color = vec4(1.5, 1.5, 1.5, 0.0);
uniform vec4 _DisplacementDirection = vec4(0.0, 1.0, 0.0, 0.0);

// unity declares _PointCount as an int, but it's set as a float
uniform float _PointCount = 0.0;
uniform vec4 _Points[16];
uniform vec4 _TintColors[16];

varying vec3 distanceEmission;

void vertex()
{
    #ifdef WORLD_SPACE
    vec3 referencePoint = UnitySpace((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
    #else
    vec3 referencePoint = UnitySpace(VERTEX);
    #endif

    // snap the reference point to the grid, on axes where the grid size isn't 0
    vec3 snapped = round((referencePoint + _DistanceGridOffset.xyz) / _DistanceGridSize.xyz) * _DistanceGridSize.xyz;
    referencePoint = vec3(
        _DistanceGridSize.x == 0.0 ? referencePoint.x : snapped.x,
        _DistanceGridSize.y == 0.0 ? referencePoint.y : snapped.y,
        _DistanceGridSize.z == 0.0 ? referencePoint.z : snapped.z);

    float displace = 0.0;
    vec3 emission = vec3(0.0);

    float distanceInverseScale = 1.0 / (_DisplaceDistanceTo - _DisplaceDistanceFrom);
    float emissionInverseScale = 1.0 / (_EmissionDistanceTo - _EmissionDistanceFrom);

    int count = min(int(_PointCount), 16);
    for (int i = 0; i < count; i++)
    {
        float d = distance(referencePoint, _Points[i].xyz);

        float displaceLerp = clamp((d - _DisplaceDistanceFrom) * distanceInverseScale, 0.0, 1.0);
        float emissionLerp = clamp((d - _EmissionDistanceFrom) * emissionInverseScale, 0.0, 1.0);

        displace += mix(_DisplaceMagnitudeFrom, _DisplaceMagnitudeTo, displaceLerp);
        emission += _TintColors[i].rgb * mix(_EmissionColorFrom, _EmissionColorTo, emissionLerp).rgb;
    }

    #ifdef OVERRIDE_DISPLACE_DIRECTION
    VERTEX += UnitySpace(_DisplacementDirection.xyz) * displace;
    #else
    VERTEX += NORMAL * displace;
    #endif

    distanceEmission = emission;
}

void fragment()
{
    ApplyDepthOffset
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), vec4(1.0));
    s.emission += distanceEmission;
    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
