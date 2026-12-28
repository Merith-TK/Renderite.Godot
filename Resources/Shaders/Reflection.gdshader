shader_type spatial;
render_mode unshaded;

// Port of Common/Reflection.shader
// samples a (mirror) reflection texture in screen space, optionally distorted by a normal map.
// in unity, stereo reflection textures are side by side, with _stereoActiveEye (or the single pass eye index) picking the
// half. here the right eye has a texture of its own (RenderTextureEntry.RightEye), _stereoActiveEye is only for others (-1 = mono)
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(ReflectionTex)
uniform sampler2D _ReflectionTex_RightEye : source_color, filter_linear_mipmap_anisotropic, repeat_disable;
MapTexture2D(NormalMap)
STData(NormalMap)

uniform vec4 _Color : source_color = vec4(1.0);
uniform float _Cutoff = 0.5;
uniform float _Distort = 0.0;
uniform float _stereoActiveEye = -1.0;

void fragment()
{
    // unity's shader has no pass for shadows
    if (IN_SHADOW_PASS) discard;
    ApplyDepthOffset
    // textures have V = 0 at the bottom
    vec2 uv = vec2(SCREEN_UV.x, 1.0 - SCREEN_UV.y);

    #ifdef _NORMALMAP
    vec3 bump = UnpackScaleNormal(SampleSTTexture(NormalMap, UV), 1.0);
    // unity adds this before the perspective divide
    uv += bump.xy * _Distort / FragmentDepth;
    #endif

    if (_stereoActiveEye >= 0.0)
    {
        uv.x *= 0.5;
        uv.x += _stereoActiveEye * 0.5;
    }

    vec4 col;
    // TextureFlags.RightEye
    if (VIEW_INDEX == VIEW_RIGHT && (_ReflectionTex_Flags & (1 << 10)) != 0)
    {
        col = _ApplyTextureProfile(texture(_ReflectionTex_RightEye, WrapCoordinates(uv, _ReflectionTex_Flags, ivec2(1))), _ReflectionTex_Flags, _ReflectionTex_Decoded);
    }
    else
    {
        col = SampleTexture(ReflectionTex, uv);
    }

    #ifdef _COLOR
    col *= _Color;
    #endif

    #ifdef _ALPHATEST
    if (col.a < _Cutoff) { discard; }
    #endif

    #ifdef _MUL_RGB_BY_ALPHA
    col.rgb *= col.a;
    #endif

    #ifdef _MUL_ALPHA_INTENSITY
    float mulfactor = (col.r + col.g + col.b) * 0.3333333;
    col.a *= mulfactor;
    #endif

    ALBEDO = col.rgb;
    SetAlpha(col.a);
    SetAlphaCutout(_Cutoff);
}
