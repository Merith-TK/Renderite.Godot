shader_type spatial;

// Port of PBSSpecular.shader (unity's Standard (Specular setup))
// specular inputs are converted to godot's metallic workflow, see SpecularToMetallic
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResonitePBSStandard.gdshaderinc"
