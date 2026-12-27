shader_type spatial;
render_mode unshaded, blend_premul_alpha, depth_draw_always;

// Port of Common/WireframeUnlitTransition.shader ("PlaneTransition/WireframeUnlit")
// transitions from a wireframe to a textured surface along a plane.
// unity uses 3 passes: a depth only pass, an alpha blended texture pass (Blend SrcAlpha OneMinusSrcAlpha), and an additive
// wireframe pass (Blend One One). here they're combined into one premultiplied alpha pass, which gives the same result:
//   out = texture.rgb * a + wire.rgb + dst * (1 - a)
// the depth only pass is approximated by writing depth in this pass (depth_draw_always).
// see ResoniteWireframe.gdshaderinc for how the geometry shader is replaced
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteWireframe.gdshaderinc"

ColorTexture2DWhite(MainTex)
STData(MainTex)

uniform vec4 _LineColor : source_color = vec4(0.0, 1.0, 1.0, 1.0);
uniform vec4 _FillColor : source_color = vec4(0.0, 0.2, 0.2, 1.0);
uniform vec4 _PlaneDir = vec4(0.0, 1.0, 0.0, 0.0);
uniform float _FillTransitionRange = 0.1;
uniform float _FillTransitionExp = 1.0;
uniform float _FillPlaneOffset = 0.0;
uniform float _WireTransitionRange = 0.1;
uniform float _WireTransitionExp = 1.0;
uniform float _WirePlaneOffset = 0.0;

// signed distance along the plane direction, in unity object space
varying float planeDistance;

void vertex()
{
    WireframeVertex
    planeDistance = dot(normalize(_PlaneDir.xyz), UnitySpace(VERTEX));
}

void fragment()
{
    // texture pass
    vec4 texColor = SampleSTTexture(MainTex, UV);
    float textureLerp = pow(clamp(((planeDistance + _FillPlaneOffset) / (_FillTransitionRange * 0.5) + 1.0) * 0.5, 0.0, 1.0), _FillTransitionExp);
    // unity discards here, which only skips the texture pass
    float textureAlpha = textureLerp == 0.0 ? 0.0 : texColor.a * textureLerp;

    // wireframe pass
    vec3 worldPos = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
    float l = WireframeLineLerp(WireframeDistances(worldPos));

    float fillLerp = (planeDistance + _FillPlaneOffset) / (_FillTransitionRange * 0.5);
    fillLerp = pow(clamp(1.0 - (fillLerp + 1.0) * 0.5, 0.0, 1.0), _FillTransitionExp);

    float wireLerp = (planeDistance + _WirePlaneOffset) / (_WireTransitionRange * 0.5);
    wireLerp = pow(clamp(1.0 - (wireLerp + 1.0) * 0.5, 0.0, 1.0), _WireTransitionExp);

    vec3 wire = _FillColor.rgb * fillLerp + _LineColor.rgb * wireLerp * l;

    ALBEDO = texColor.rgb * textureAlpha + wire;
    ALPHA = textureAlpha;
}
