shader_type spatial;
// Port of Debug/Debug.shader: shows a vertex attribute as a color, saturate(data * _Scale + _Offset), in unity space.
// Keywords: _POSITION (default), _COLOR, _COLOR_ALPHA, _NORMAL, _TANGENT, _TANGENT4, _UV0 - _UV3, _BITANGENT; _NORMALIZE
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

#if !defined(_POSITION) && !defined(_COLOR) && !defined(_COLOR_ALPHA) && !defined(_NORMAL) && !defined(_TANGENT) && !defined(_TANGENT4) && !defined(_UV0) && !defined(_UV1) && !defined(_UV2) && !defined(_UV3) && !defined(_BITANGENT)
#define _POSITION
#endif

uniform vec4 _Scale = vec4(1.0, 1.0, 1.0, 0.0);
uniform vec4 _Offset = vec4(0.0);

varying vec3 data;
#ifdef _BITANGENT
varying vec3 debugNormal;
varying vec4 debugTangent;
#endif

void vertex()
{
#if defined(_POSITION)
    data = UnitySpace(VERTEX);
#elif defined(_COLOR)
    data = COLOR.rgb;
#elif defined(_COLOR_ALPHA)
    data = COLOR.aaa;
#elif defined(_NORMAL)
    data = UnityRawNormal;
#elif defined(_TANGENT)
    data = UnityRawTangent.xyz;
#elif defined(_TANGENT4)
    data = UnityRawTangent.www;
#elif defined(_UV0)
    data = vec3(UV, 0.0);
#elif defined(_UV1)
    data = vec3(UV2, 0.0);
#elif defined(_UV2)
    data = vec3(UnityUV2, 0.0);
#elif defined(_UV3)
    data = vec3(UnityUV3, 0.0);
#elif defined(_BITANGENT)
    data = vec3(0.0);
    debugNormal = UnityRawNormal;
    debugTangent = UnityRawTangent;
#endif
}

void fragment()
{
    vec3 d = data;
#ifdef _BITANGENT
    d = cross(debugNormal, debugTangent.xyz) * debugTangent.w;
#endif
#ifdef _NORMALIZE
    d = normalize(d);
#endif
    ALBEDO = clamp((d * _Scale.xyz) + _Offset.xyz, 0.0, 1.0);
}
