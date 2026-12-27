shader_type spatial;
// Port of Debug/DebugChannel.shader: shows one texture channel as grayscale. Keywords: _R (default), _G, _B, _A
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

#if !defined(_R) && !defined(_G) && !defined(_B) && !defined(_A)
#define _R
#endif

ColorTexture2DWhite(MainTex)
STData(MainTex)

void fragment()
{
    vec4 col = SampleSTTexture(MainTex, UV);
#if defined(_R)
    ALBEDO = col.rrr;
#elif defined(_G)
    ALBEDO = col.ggg;
#elif defined(_B)
    ALBEDO = col.bbb;
#else
    ALBEDO = col.aaa;
#endif
}
