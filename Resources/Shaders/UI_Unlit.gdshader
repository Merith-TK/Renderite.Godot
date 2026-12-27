shader_type spatial;
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteStencil.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"


ColorTexture2DWhite(MainTex)
STData(MainTex)

MapTexture2DOne(MaskTex)
STData(MaskTex)

uniform vec4 _Tint : source_color = vec4(1.0);
uniform vec4 _OverlayTint : source_color = vec4(1.0,1.0,1.0,0.5);
uniform float _Cutoff = 0.98;
uniform vec4 _Rect = vec4(0,0,1,1);

#ifdef OVERLAY
uniform sampler2D depthTexture : hint_depth_texture;
#endif

DefineRectClip

#ifdef TEXTURE_LERPCOLOR
varying vec4 LerpColor;
#endif

void vertex() 
{
    StartRectClip
    
    #ifdef TEXTURE_LERPCOLOR
    LerpColor = UnityRawTangent;
    #endif
}

void fragment() 
{
    ApplyDepthOffset
    DoRectClip(_Rect);
    
    vec4 color = SampleSTTexture(MainTex, UV);
    #ifdef TEXTURE_NORMALMAP
    color = vec4(UnpackScaleNormal(color, 1) * 0.5 + 0.5, 1);
    #endif
    
    #ifdef TEXTURE_LERPCOLOR
    float l = (color.r + color.g + color.b) * 0.3333333333;
    vec4 lerpColor = lerp(COLOR, LerpColor, l) * _Tint;

    color = vec4(lerpColor.rgb, lerpColor.a * color.a);
    #else
    color *= COLOR * _Tint;
    #endif
    
    #if defined(_MASK_TEXTURE_MUL) || defined(_MASK_TEXTURE_CLIP)
    vec4 mask = SampleSTTexture(MaskTex, UV * _MainTex_ST.xy + _MainTex_ST.zw);

    float mul = (mask.r + mask.g + mask.b) * 0.3333333 * mask.a;

    #ifdef _MASK_TEXTURE_MUL
    color.a *= mul;
    #endif
    
    #ifdef _MASK_TEXTURE_CLIP
    if (mul - _Cutoff <= 0.0) 
    {
        discard;
    }
    #endif
    
    #endif
    
    #if defined(ALPHACLIP) && !defined(_MASK_TEXTURE_CLIP)
    clip(color.a - _Cutoff);
    #endif
    
    #ifdef OVERLAY
    float sceneZ = SceneLinearDepth(depthTexture);
    float partZ = FragmentDepth;
    if (partZ > sceneZ) { color *= _OverlayTint; }
    #endif
    
    ALBEDO = color.rgb;
    SetAlpha(color.a);
    ApplyColorMask
}