shader_type spatial;
// Port of Billboard/BillboardUnlit.shader ("Billboard/Unlit"), plus Billboard.cginc.
// Unity turns every point of a point mesh into a camera facing quad with a geometry shader. Here MeshInstance renders this
// with MeshAsset's billboard variant mesh instead, where every point is already 4 vertices (corner = VERTEX_ID % 4) with
// the point's data, and vertex() moves each corner into place. Per point data (_POINT_SIZE, _POINT_ROTATION) comes from
// the normal: (size x, size y, rotation)
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

ColorTexture2DWhite(Tex)
STData(Tex)
uniform vec4 _RightEye_ST = vec4(1.0, 1.0, 0.0, 0.0);
uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Cutoff = 0.5;
uniform vec4 _PointSize = vec4(0.1, 0.1, 0.0, 0.0);
ColorTexture2DBlack(OffsetTex)
STData(OffsetTex)
uniform vec4 _OffsetMagnitude = vec4(0.1, 0.1, 0.0, 0.0);
uniform float _PolarPow = 1.0;

varying vec2 billboardUv;

void vertex()
{
    int corner = VERTEX_ID % 4;
    vec2 c = corner == 0 ? vec2(-1.0, -1.0) : corner == 1 ? vec2(1.0, -1.0) : corner == 2 ? vec2(1.0, 1.0) : vec2(-1.0, 1.0);
    vec3 pointData = UnityRawNormal;

    // the math is done in unity space, since the godot side is mirrored (which flips the cross products)
    vec3 center = UnitySpace((MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz);
    vec3 forward = -normalize(UnitySpace(CAMERA_POSITION_WORLD) - center);

    vec3 m2 = forward;
    vec3 m0 = normalize(cross(vec3(0.0, 1.0, 0.0), m2));
    vec3 m1 = normalize(cross(m2, m0));

#ifdef _POINT_ROTATION
    // rotate_by_angle
    float angle = pointData.z;
    vec3 r0 = cos(angle) * m0 - sin(angle) * m1;
    vec3 r1 = sin(angle) * m0 + cos(angle) * m1;
    m0 = r0;
    m1 = r1;
#endif

    // unity uses the length of the first row of unity_ObjectToWorld, which mirroring doesn't change
    float scale = length(vec3(MODEL_MATRIX[0][0], MODEL_MATRIX[1][0], MODEL_MATRIX[2][0]));

    vec2 size = _PointSize.xy;
#ifdef _POINT_SIZE
    size *= pointData.xy;
#endif
    size *= scale;

    vec3 cornerWorld = UnitySpace(center + m0 * size.x * c.x + m1 * size.y * c.y);
    POSITION = PROJECTION_MATRIX * VIEW_MATRIX * vec4(cornerWorld, 1.0);

    billboardUv = c * 0.5 + 0.5;
#if defined(_TEXTURE) && defined(_POINT_UV)
    // the point's uv rect: UV0 = center, UV1 = size
    billboardUv = UV + UV2 * (billboardUv - 0.5);
#endif
}

void fragment()
{
#if defined(_TEXTURE)

#ifdef _RIGHT_EYE_ST
    vec4 st = VIEW_INDEX == VIEW_RIGHT ? _RightEye_ST : _Tex_ST;
#else
    vec4 st = _Tex_ST;
#endif

#ifdef _POLARUV
    // unity's PolarMapping, the derivatives are picked so the angle wrap doesn't drop to the smallest mip
    vec2 uv = PolarUV(billboardUv * 2.0 - 1.0, _PolarPow) * st.xy + st.zw;
    vec2 coord1 = vec2(fmod((abs(uv.x) + 0.5), 1.0), uv.y); // fmod is a macro, keep the parentheses
    vec2 uvddx = dFdx(uv);
    vec2 uvddy = dFdy(uv);
    vec2 ddx1 = dFdx(coord1);
    vec2 ddy1 = dFdy(coord1);
    if (length(ddx1) + length(ddy1) < length(uvddx) + length(uvddy))
    {
        uvddx = ddx1;
        uvddy = ddy1;
    }
#else
    vec2 uv = billboardUv * st.xy + st.zw;
#endif

#ifdef _OFFSET_TEXTURE
    vec4 offset = SampleSTTexture(OffsetTex, billboardUv);
    uv += offset.xy * _OffsetMagnitude.xy;
#endif

#ifdef _POLARUV
    vec4 col = _ApplyTextureProfile(_SampleTextureGrad(_Tex_Nearest, _Tex_Anisotropic, _Tex_Clamped, uv, _Tex_Flags, uvddx, uvddy), _Tex_Flags, _Tex_Decoded);
#else
    vec4 col = SampleTexture(Tex, uv);
#endif

#ifdef _COLOR
    col *= _Color;
#endif

#elif defined(_COLOR)
    vec4 col = _Color;
#else
    vec4 col = vec4(1.0);
#endif

#ifdef _ALPHATEST
    clip(col.a - _Cutoff);
#endif

    EVR_APPLY_VERTEX_COLORS_FRAG(col)

#ifdef _MUL_RGB_BY_ALPHA
    col.rgb *= col.a;
#endif

    // this is for external camera blending, so additive shaders output alpha
#ifdef _MUL_ALPHA_INTENSITY
    float mulfactor = (col.r + col.g + col.b) * 0.3333333;
    col.a *= mulfactor;
#endif

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
