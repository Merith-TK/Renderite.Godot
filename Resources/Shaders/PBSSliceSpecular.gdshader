shader_type spatial;

// Port of PBSSliceSpecular.shader
// the unity shader checks this keyword without declaring it, so it never has an effect there
#ifdef _SPECULARMAP
#undef _SPECULARMAP
#endif
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResonitePBSSlice.gdshaderinc"
