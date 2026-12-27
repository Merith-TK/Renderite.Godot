shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSDistanceLerpSpecularTransparent.shader
#define PBS_SPECULAR
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSDistanceLerp.gdshaderinc"
