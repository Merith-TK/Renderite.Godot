shader_type spatial;
// Port of Debug/UVRect.shader: _InnerColor inside the UV rect _Rect, _OuterColor outside. RECTCLIP clips by UV
// against _ClipRect (unity uses the uv here, not the position like the UI shaders)
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

uniform vec4 _Rect = vec4(0.25, 0.25, 0.75, 0.75);
uniform vec4 _ClipRect = vec4(0.0, 0.0, 1.0, 1.0);
uniform vec4 _OuterColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _InnerColor : source_color = vec4(1.0);

void fragment()
{
    ApplyDepthOffset
#ifdef RECTCLIP
    clip(Get2DClipping(UV, _ClipRect) - 0.1);
#endif
    vec4 c = mix(_OuterColor, _InnerColor, Get2DClipping(UV, _Rect));
    ALBEDO = c.rgb;
    SetAlpha(c.a);
}
