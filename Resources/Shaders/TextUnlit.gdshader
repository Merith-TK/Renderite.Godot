shader_type spatial;
// Port of Text/TextUnlit.shader ("Text/Unlit"), see ResoniteText.gdshaderinc
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteText.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

void vertex()
{
    TextVertex
}

void fragment()
{
    ApplyDepthOffset
    float clipValue;
    vec4 c = TextColor(UV, COLOR, clipValue);
    clip(clipValue);

    ALBEDO = c.rgb;
    SetAlpha(c.a);
}
