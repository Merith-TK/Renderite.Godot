shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSDisplaceSpecularTransparent.shader
#define PBS_SPECULAR
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSDisplace.gdshaderinc"
