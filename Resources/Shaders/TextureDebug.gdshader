shader_type spatial;
// Port of Common/TextureDebug.shader: shows one texture channel as grayscale (_TextureChannel 0 - 3 = r, g, b, a), or the
// texture as is for any other value
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)

uniform float _TextureChannel = 0.0;

void fragment()
{
    vec4 col = SampleSTTexture(MainTex, UV);
    if (_TextureChannel == 0.0) col.rgb = col.rrr;
    else if (_TextureChannel == 1.0) col.rgb = col.ggg;
    else if (_TextureChannel == 2.0) col.rgb = col.bbb;
    else if (_TextureChannel == 3.0) col.rgb = col.aaa;
    ALBEDO = col.rgb;
}
