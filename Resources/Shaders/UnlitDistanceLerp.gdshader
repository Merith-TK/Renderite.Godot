shader_type spatial;
render_mode unshaded;

// Port of Special/UnlitDistanceLerp.shader
// lerps between a near and far texture/color based on the distance to _Point (unity world or local space)
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

#if !defined(WORLD_SPACE) && !defined(LOCAL_SPACE)
#define WORLD_SPACE
#endif

uniform vec4 _Point = vec4(0.0);
uniform float _Distance = 1.0;
uniform float _Transition = 0.1;
uniform float _Cutoff = 0.5;

ColorTexture2DWhite(NearTex)
STData(NearTex)
ColorTexture2DWhite(FarTex)
STData(FarTex)

uniform vec4 _NearColor : source_color = vec4(1.0);
uniform vec4 _FarColor : source_color = vec4(1.0);


varying vec3 position;

void vertex()
{
    // unity space, so it can be compared against _Point
    #ifdef WORLD_SPACE
    position = UnitySpace((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
    #else
    position = UnitySpace(VERTEX);
    #endif
}

void fragment()
{
    ApplyDepthOffset
    float dist = distance(_Point.xyz, position) - _Distance;
    float l = clamp((dist / _Transition) + _Transition * 0.5, 0.0, 1.0);

    vec4 cNear = SampleSTTexture(NearTex, UV) * _NearColor;
    vec4 cFar = SampleSTTexture(FarTex, UV) * _FarColor;
    vec4 c = mix(cNear, cFar, l);

    #ifdef _ALPHATEST
    if (c.a < _Cutoff) { discard; }
    #endif

    ALBEDO = c.rgb;
    SetAlpha(c.a);
    SetAlphaCutout(_Cutoff);
}
