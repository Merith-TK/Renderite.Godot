shader_type spatial;

// Port of Filters/Refract.shader, see the include
// unity's shader declares _ZTest but doesn't use it (unlike Refract_PerObject), so it's always depth tested normally
#undef ZTEST_MODE
#define ZTEST_MODE 0
#include "res://Resources/ShaderIncs/Filters/Refract.gdshaderinc"
