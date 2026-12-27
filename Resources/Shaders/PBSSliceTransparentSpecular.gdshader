shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSSliceTransparentSpecular.shader
#define PBS_SPECULAR
// the unity shader checks this keyword without declaring it, so it never has an effect there
#ifdef _SPECULARMAP
#undef _SPECULARMAP
#endif
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSSlice.gdshaderinc"
