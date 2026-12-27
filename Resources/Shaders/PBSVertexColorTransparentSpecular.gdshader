shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSVertexColorTransparentSpecular.shader
#define PBS_SPECULAR
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"

void fragment()
{
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), COLOR);
    PBSAlphaClip(s.color.a);
    PBSApplySurface(s);
    PBSApplyAlpha(s.color.a);
}
