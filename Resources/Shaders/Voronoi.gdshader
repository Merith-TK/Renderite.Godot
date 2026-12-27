shader_type spatial;
// Port of ToonShading/Resources/Voronoi.shader ("Hidden/Voronoi"), the animated voronoi noise ToonWater.cs renders into
// _VoronoiTex. Unity draws it as a full screen blit (Cull Off, ZWrite Off, ZTest Always), here it's unlit on the mesh
render_mode unshaded, cull_disabled, depth_draw_never, depth_test_disabled;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

// declared by unity but unused
ColorTexture2DWhite(MainTex)
uniform float _WaveScale = 0.0;
uniform float _WaveHeight = 0.0;

vec2 random2(vec2 p)
{
    return fract(sin(vec2(dot(p, vec2(127.1, 311.7)), dot(p, vec2(269.5, 183.3)))) * 43758.5453);
}

void fragment()
{
    vec2 st = UV * (10.0 - _WaveScale * 10.0);

    vec2 i_st = floor(st);
    vec2 f_st = fract(st);

    float m_dist = 10.0;
    for (int j = -1; j <= 1; j++)
    {
        for (int i = -1; i <= 1; i++)
        {
            vec2 neighbor = vec2(float(i), float(j));
            vec2 p = random2(i_st + neighbor);
            p = 0.5 + 0.5 * sin(TIME + 6.2831 * p);
            m_dist = min(m_dist, length(neighbor + p - f_st));
        }
    }
    ALBEDO = vec3(m_dist);
}
