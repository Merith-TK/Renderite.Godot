shader_type spatial;

// Port of PBSDualSidedSpecular.shader
#define PBS_SPECULAR
#define DEFAULT_CULL_MODE 0
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

void fragment()
{
    ApplyDepthOffset
    // godot flips NORMAL for back faces when culling is disabled, which matches unity's o.Normal.z *= -1 on back faces
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), COLOR);
    PBSAlphaClip(s.color.a);
    PBSApplySurface(s);
}
