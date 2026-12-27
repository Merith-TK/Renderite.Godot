shader_type spatial;
render_mode depth_draw_always;

// Port of PBSRimTransparentZWriteSpecular.shader
// unity draws a depth only pass (ColorMask 0) first, godot's closest equivalent is writing depth in the transparent pass
#define PBS_SPECULAR
// the unity shader checks this keyword without declaring it, so it never has an effect there
#ifdef _ALBEDOTEX
#undef _ALBEDOTEX
#endif
#define PBS_TRANSPARENT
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
    PBSApplyAlpha(s.color.a);
}
