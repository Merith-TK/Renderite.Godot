shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSSliceTransparent.shader
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSSlice.gdshaderinc"
