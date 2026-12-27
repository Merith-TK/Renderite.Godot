shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

// Port of PBSDualSidedTransparentSpecular.shader
// unity renders this in two passes, back faces and then front faces, so the front always blends over the back
// RENDERITE_PASSES _FrontPass 0 1
#define PBS_SPECULAR
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform float _FrontPass = 1.0;

void fragment()
{
    ApplyDepthOffset
    if (FRONT_FACING != (_FrontPass > 0.5)) { discard; }

    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), COLOR);
    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
