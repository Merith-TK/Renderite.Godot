shader_type spatial;
render_mode depth_draw_opaque;

// Port of PBSTriplanarTransparentSpecular.shader
#define PBS_SPECULAR
#define PBS_TRANSPARENT
#include "res://Resources/ShaderIncs/ResonitePBSTriplanar.gdshaderinc"
