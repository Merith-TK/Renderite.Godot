shader_type spatial;
// Port of UI/UI_TextUnlit.shader ("UI/TextUnlit"), see ResoniteText.gdshaderinc. Adds rect clipping (RECTCLIP), tinting
// where the text is behind other geometry (OVERLAY), stencil and color mask
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteText.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _OverlayTint : source_color = vec4(1.0, 1.0, 1.0, 0.5);
uniform vec4 _Rect = vec4(0.0, 0.0, 1.0, 1.0);

DefineRectClip

#ifdef OVERLAY
uniform sampler2D _TextSceneDepth : hint_depth_texture, filter_nearest;
#endif

void vertex()
{
    StartRectClip
    TextVertex
}

void fragment()
{
    ApplyDepthOffset
    DoRectClip(_Rect);

    float clipValue;
    vec4 c = TextColor(UV, COLOR, clipValue);
    clip(clipValue);

#ifdef OVERLAY
    if (FragmentDepth > SceneLinearDepth(_TextSceneDepth)) c *= _OverlayTint;
#endif

    ALBEDO = c.rgb;
    SetAlpha(c.a);
    ApplyColorMask
}
