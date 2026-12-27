shader_type spatial;
// Port of Xiexes/Main/Shaders/XSToonStenciler.shader: an empty (fixed function, white) pass that only exists to write the
// stencil buffer, usually with _colormask 0. Cull comes from _Culling, the color mask from _colormask (both unmapped
// property names, so they arrive as uniforms). Stencil Fail/ZFail ops and _srcblend/_dstblend aren't supported
render_mode unshaded, cull_disabled, blend_mix;

#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"

uniform float _Offset = 0.0;
uniform float _Culling = 1.0;
uniform float _colormask = 15.0;

void fragment()
{
    int cullMode = int(_Culling + 0.5);
    if ((cullMode == 2 && !FRONT_FACING) || (cullMode == 1 && FRONT_FACING)) discard;

    ALBEDO = vec3(1.0);
    // godot has no color write mask, a zero mask is emulated with a fully transparent fragment (it still writes stencil)
    ALPHA = _colormask < 0.5 ? 0.0 : 1.0;
    ApplyColorMask
}
