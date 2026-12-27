shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSVertexColorTransparent.shader
// unity declares the vertex color keywords without a "none" option, so one of them is always enabled
#if !defined(VCOLOR_ALBEDO) && !defined(VCOLOR_EMIT) && !defined(VCOLOR_METALLIC)
#define VCOLOR_ALBEDO
#endif
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"

void fragment()
{
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), COLOR);
    PBSAlphaClip(s.color.a);
    PBSApplySurface(s);
    ALPHA = s.color.a;
}
