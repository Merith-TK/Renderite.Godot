shader_type spatial;
// Port of Special/PBSVoronoiCrystal.shader, an animated voronoi pattern with separate cell and edge surfaces

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PBS_LIT
#define PBS_USE_NORMAL_MAP
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _Scale = vec4(1.0, 1.0, 0.0, 0.0);

uniform vec4 _ColorTint : source_color = vec4(1.0);
ColorTexture2DWhite(ColorGradient)
uniform vec4 _EmissionColor : source_color = vec4(0.0);
ColorTexture2DWhite(EmissionGradient)
// a gradient like the others, so usually sRGB. it has to be decoded before filtering like in unity
ColorTexture2DWhite(GlossGradient)
MapTexture2D(NormalMap)
STData(NormalMap)

uniform float _AnimationOffset = 0.0;
uniform float _NormalStrength = 1.0;

uniform float _EdgeThickness = 0.1;
uniform vec4 _EdgeColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _EdgeEmission : source_color = vec4(0.0);
uniform float _EdgeGloss = 0.8;
uniform float _EdgeMetallic = 0.1;
uniform float _EdgeNormalStrength = 0.5;

uniform float _Glossiness = 0.5;
uniform float _Metallic = 0.0;

// unity uses a dummy "_Global" texture to get a uv with its own tiling/offset
STData(Global)

vec2 random2(vec2 p)
{
    return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453);
}

void fragment()
{
    ApplyDepthOffset
    vec2 uv = (UV * _Global_ST.xy + _Global_ST.zw) * _Scale.xy;

    vec2 i_uv = floor(uv);
    vec2 f_uv = fract(uv);

    float minDist = 2.0;
    float secondMinDist = 2.0;
    vec2 minPoint = vec2(0.0);

    for (int y = -1; y <= 1; y++)
    {
        for (int x = -1; x <= 1; x++)
        {
            vec2 neighbor = vec2(float(x), float(y));
            vec2 tile = i_uv + neighbor;

            // hlsl's % is a truncated fmod, so negative tiles need the fixups below
            tile = tile - _Scale.xy * trunc(tile / _Scale.xy);
            if (tile.x < 0.0) tile.x += _Scale.x;
            if (tile.y < 0.0) tile.y += _Scale.y;

            vec2 p = random2(tile);
            vec2 origPoint = p;

            p = 0.5 + 0.5 * sin(_AnimationOffset + 6.2831 * p);

            vec2 diff = neighbor + p - f_uv;
            float dist = length(diff);

            if (dist < minDist)
            {
                secondMinDist = minDist;
                minDist = dist;
                minPoint = origPoint;
            }
            else if (dist < secondMinDist) secondMinDist = dist;
        }
    }

    vec2 cellOffset = 0.5 + 0.5 * sin(_AnimationOffset + 6.2831 * minPoint);

    float borderDist = secondMinDist - minDist;

    float aaf = fwidth(borderDist);
    float borderLerp = smoothstep(_EdgeThickness - aaf, _EdgeThickness, borderDist);

    // unity normalizes without a check, which gives NaN pixels where the border distance is flat across the pixel
    // (screen y points down in godot and up in unity)
    vec2 borderGradient = vec2(dFdx(borderDist), -dFdy(borderDist));
    vec2 edgeDir = (dot(borderGradient, borderGradient) > 0.0 ? normalize(borderGradient) : vec2(0.0)) * _EdgeNormalStrength;

    vec3 edgeNormal = normalize(vec3(edgeDir, 1.0));
    vec2 normalUv = UV * _NormalMap_ST.xy + _NormalMap_ST.zw;
    vec3 cellNormal = UnpackScaleNormal(SampleTexture(NormalMap, normalUv + minPoint), _NormalStrength);

    vec3 cellColor = SampleTexture(ColorGradient, cellOffset).rgb * _ColorTint.rgb;
    vec3 cellEmission = SampleTexture(EmissionGradient, cellOffset).rgb * _EmissionColor.rgb;

    SetNormalMap(mix(edgeNormal, cellNormal, borderLerp));
    vec3 albedo = mix(_EdgeColor.rgb, cellColor, borderLerp);
    float metallic = mix(_EdgeMetallic, _Metallic, borderLerp);
    float smoothness = mix(_EdgeGloss, _Glossiness * SampleTexture(GlossGradient, minPoint).r, borderLerp);
    PBSLighting lighting = PBSResolveLighting(albedo, vec4(metallic, 0.0, 0.0, smoothness));
    PBSApplyLighting(lighting);
    EMISSION = mix(_EdgeEmission.rgb, cellEmission, borderLerp);
}
