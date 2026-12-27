shader_type spatial;

// Port of PBSStencil.shader
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"

void fragment()
{
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), vec4(1.0));
    PBSApplySurface(s);
    ApplyColorMask
}
