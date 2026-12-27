shader_type spatial;
// Port of Testing/CADShader.shader (Shader Forge): a flat colored surface with an inverted hull outline. Unity draws the
// outline pass (Cull Front, extruded along the normals) and then the surface (Cull Back), here they're two chained passes
// with the culling done in fragment()
// RENDERITE_PASSES _CADOutline 1 0
render_mode unshaded, cull_disabled;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform float _CADOutline = 0.0;
uniform float _OutlineWidth = 0.1;
uniform vec4 _OutlineColor : source_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 _Color : source_color = vec4(1.0);

void vertex()
{
    if (_CADOutline > 0.5) VERTEX += NORMAL * _OutlineWidth;
}

void fragment()
{
    bool outline = _CADOutline > 0.5;
    if (outline == FRONT_FACING) discard;
    ALBEDO = outline ? _OutlineColor.rgb : _Color.rgb;
}
