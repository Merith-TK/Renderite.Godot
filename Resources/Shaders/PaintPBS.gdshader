shader_type spatial;
// Port of Special/Art/PaintPBS.shader ("Art/PaintPBS"), a brush stroke: the alpha comes from several scrolled samples of
// a paint pattern, faded out at the sides of the stroke (uv x). Unity uses alpha:fade, which is godot's blend_mix
render_mode blend_mix;

#define PBS_LIT
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

uniform vec4 _Color : source_color = vec4(1.0);
ColorTexture2DWhite(MainTex)
STData(MainTex)
MapTexture2DOne(PaintTex)
STData(PaintTex)
uniform vec4 _PaintTexOffsets = vec4(0.0, 0.333, 0.5, 0.777);
uniform vec4 _PaintTexShifts = vec4(-0.7, 0.2, -0.4, 1.0);
uniform vec4 _PaintTexScales = vec4(1.0, 0.95, 0.89, 1.13);
uniform float _SideFadeSize = 0.1;
uniform float _Glossiness = 0.5;
uniform float _Metallic = 0.0;
uniform float _Pow = 1.0;
uniform float _PaintBias = 0.0;
uniform float _PaintGain = 1.0;
uniform float _OutputScale = 10.0;

void fragment()
{
    vec2 mainUv = UV * _MainTex_ST.xy + _MainTex_ST.zw;
    vec2 paintUv = UV * _PaintTex_ST.xy + _PaintTex_ST.zw;

    vec4 c = SampleTexture(MainTex, mainUv) * _Color;
    PBSLighting l = PBSResolveLighting(c.rgb, vec4(_Metallic, 0.0, 0.0, _Glossiness));
    PBSApplyLighting(l);

    c.a *= saturate(min(mainUv.x / _SideFadeSize, (1.0 - mainUv.x) / _SideFadeSize));

    vec4 offsets = paintUv.y * _PaintTexScales + _PaintTexOffsets + paintUv.x * _PaintTexShifts;

    vec4 p = vec4(
        SampleTexture(PaintTex, vec2(paintUv.x, offsets.x)).r,
        SampleTexture(PaintTex, vec2(paintUv.x, offsets.y)).g,
        SampleTexture(PaintTex, vec2(paintUv.x, offsets.z)).b,
        SampleTexture(PaintTex, vec2(paintUv.x, offsets.w)).a);

    float paint = (p.x + p.y + p.z + p.w) * 0.25 * _PaintGain + _PaintBias;

    ALPHA = saturate((c.a + pow(paint, _Pow) - 1.0) * _OutputScale);
}
