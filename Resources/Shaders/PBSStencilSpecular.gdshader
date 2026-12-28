shader_type spatial;

// Port of PBSStencilSpecular.shader
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#define PROBES_PER_OBJECT
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

void fragment()
{
    ApplyDepthOffset
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), vec4(1.0));
    PBSApplySurface(s);
    ApplyColorMask
}
