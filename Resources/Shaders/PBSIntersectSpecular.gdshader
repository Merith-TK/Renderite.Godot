shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSIntersectSpecular.shader
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResonitePBSIntersect.gdshaderinc"
