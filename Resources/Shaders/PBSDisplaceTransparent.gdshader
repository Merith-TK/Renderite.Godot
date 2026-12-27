shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSDisplaceTransparent.shader
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSDisplace.gdshaderinc"
