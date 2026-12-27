shader_type spatial;
render_mode cull_disabled, depth_draw_opaque;

// Port of PBSDualSidedTransparentSpecular.shader
// unity renders this in two passes (back faces, then front faces), here it's a single pass with culling disabled
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"

void fragment()
{
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), COLOR);
    PBSApplySurface(s);
    ALPHA = s.color.a;
}
