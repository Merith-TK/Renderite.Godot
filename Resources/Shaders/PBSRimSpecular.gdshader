shader_type spatial;

// Port of PBSRimSpecular.shader
#define PBS_SPECULAR
#include "res://Resources/ShaderIncs/ResonitePBSSurface.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _RimColor : source_color = vec4(1.0, 0.0, 0.0, 1.0);
uniform float _RimPower = 3.0;

void fragment()
{
    ApplyDepthOffset
    PBSSurface s = PBSSampleSurface(PBSMainUV(UV), vec4(1.0));
    float rim = PBSRimFactor(TangentToViewNormal(s.normal), VIEW);
    s.emission += _RimColor.rgb * pow(max(rim, 1e-4), _RimPower);
    PBSApplySurface(s);
}
