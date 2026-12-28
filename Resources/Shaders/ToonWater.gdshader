shader_type spatial;
// Port of ToonShading/ToonWater.shader: toon lit water with voronoi waves, crests where the waves peak or meet geometry,
// and the (refracted) scene behind it showing through depending on depth.
// In unity a ToonWater.cs script sets _VoronoiTex, _NoiseTex, _ReflectionTex, _InverseView and _PlanarReflections, which
// never happens in Resonite: the textures stay at their defaults, the camera matrix comes from godot, and since
// _PlanarReflections stays 0 there are no reflections (unity's indirect specular is zero)
render_mode depth_draw_never;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
// the surface always sets a normal map
#define PBS_USE_NORMAL_MAP
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteToon.gdshaderinc"

uniform float _Mode = 0.0;
uniform float _Cutoff = 0.5;
uniform vec4 _Color : source_color = vec4(1.0);
ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2DOne(SpecGlossMap)
uniform vec4 _SpecColor : source_color = vec4(0.0);
uniform float _Glossiness = 0.5;
NormalTexture2D(BumpMap)
uniform float _BumpScale = 1.0;
ColorTexture2DWhite(EmissionMap)
uniform vec4 _EmissionColor : source_color = vec4(0.0);
uniform float _WaveHeight = 0.0;
uniform float _WaveScale = 0.5;
uniform float _WaveCrest = 0.5;
uniform float _SeparateVoronoi = 0.0;
// unity defaults these to gray, godot has no gray default
MapTexture2DOne(VoronoiTex)
MapTexture2DOne(NoiseTex)

uniform sampler2D _ToonWaterScreen : hint_screen_texture, filter_linear, repeat_disable;
uniform sampler2D _ToonWaterDepth : hint_depth_texture, filter_nearest, repeat_disable;

// object space vertex height, after the waves
varying float waterHeight;

vec2 random2(vec2 p)
{
    return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453);
}

float Voronoi(vec2 uv, float time)
{
    vec2 st = uv * (10.0 - _WaveScale * 10.0);

    vec2 i_st = floor(st);
    vec2 f_st = fract(st);

    float m_dist = 10.0;
    for (int j = -1; j <= 1; j++)
    {
        for (int i = -1; i <= 1; i++)
        {
            vec2 neighbor = vec2(float(i), float(j));
            vec2 p = random2(i_st + neighbor);
            p = 0.5 + 0.5 * sin(time + 6.2831 * p);
            float dist = length(neighbor + p - f_st);
            m_dist = min(m_dist, dist);
        }
    }
    return m_dist;
}

// refract projection UVs, used for the transmission/visibility and crests
vec2 Refraction(vec2 uv, float time)
{
    // unity's float2 sin() assigned to a float takes .x
    uv.x += (0.1 * sin((1.0 - uv.xy) * 0.25 * _WaveHeight * sin(time) * sin(uv.y * 50.0))).x;
    return uv;
}

void vertex()
{
    float voronoi;
    if (_SeparateVoronoi == 1.0) voronoi = Voronoi(UV2, TIME);
    else voronoi = SampleTextureLod(VoronoiTex, UV, 0.0).r;
    VERTEX.y += voronoi * _WaveHeight;
    waterHeight = VERTEX.y;
}

void fragment()
{
    // unity's uv_MainTex, the surface shader applies _MainTex_ST
    vec2 uv = UV * _MainTex_ST.xy + _MainTex_ST.zw;

    float voronoi;
    if (_SeparateVoronoi == 1.0) voronoi = Voronoi(uv, TIME);
    else voronoi = SampleTexture(VoronoiTex, uv).r;

    vec2 refractedUv = Refraction(SCREEN_UV, TIME);

    // world position of the scene at the refracted position (y isn't affected by godot's mirrored x), plus the wave height
    float depth = texture(_ToonWaterDepth, refractedUv).x;
    vec4 viewPos = INV_PROJECTION_MATRIX * vec4(refractedUv * 2.0 - 1.0, depth, 1.0);
    viewPos.xyz /= viewPos.w;
    vec3 refractedWorldPos = (INV_VIEW_MATRIX * vec4(viewPos.xyz, 1.0)).xyz;
    refractedWorldPos.y += waterHeight;

    // crests: wave peaks and intersections
    float noise = SampleTexture(NoiseTex, uv * 1.5 + TIME / 20.0).r;
    float crest = max(pow(voronoi * 1.5, 10.0) * (_WaveHeight * 10.0) - noise * 20.0, 0.0);
    crest += max((refractedWorldPos.y * 1.5) * (_WaveHeight * 1000.0) - noise * (100.0 * _WaveHeight), 0.0);
    crest = min(step(0.9, crest), 1.0) * _WaveCrest;

    // visibility of what's behind the water
    float visibility = max(pow(_Transmission, max(-refractedWorldPos.y, 0.0)) - (1.0 - _Transmission), 0.0);
    vec3 grabTex = texture(_ToonWaterScreen, refractedUv).rgb;
    vec3 finalWater = mix(_Color.rgb, grabTex * _Color.rgb, visibility);

    vec4 specGloss = SampleTexture(SpecGlossMap, uv);
    vec3 normal = UnpackScaleNormal(SampleTexture(BumpMap, uv), _BumpScale);

    ToonSetSurface(finalWater + crest, specGloss.rgb * _SpecColor.rgb, specGloss.a * _Glossiness, normal)
    // no planar reflections: indirect diffuse only
    ALBEDO = toonDiffuse;
    METALLIC = 0.0;
    SPECULAR = 0.0;
    EMISSION = SampleTexture(EmissionMap, uv).rgb * _EmissionColor.rgb + ToonFresnel(toonDiffuse, VIEW, pbsNormal);
}
