shader_type spatial;
// Port of Testing/UnlitPolarMapping.shader: an unlit texture with polar UVs (radius power _Pow)
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)
uniform float _Pow = 1.0;

void fragment()
{
    ALBEDO = SamplePolarSTTexture(MainTex, PolarUV(UV * 2.0 - 1.0, _Pow)).rgb;
}
