shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSSliceTransparent.shader
// the unity shader checks this keyword without declaring it, so it never has an effect there
#ifdef _ALPHACLIP
#undef _ALPHACLIP
#endif
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSSlice.gdshaderinc"
