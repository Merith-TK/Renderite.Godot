shader_type spatial;
// Port of Special/Depth_Shader_PlayerFinder_1.shader ("Depth Finder AmplifyShader"): a player only camera image, color
// burned with scrolling static, lightened against a background color, tinted and multiplied by a pixel pattern
render_mode cull_disabled, shadows_disabled;

#define PBS_LIT
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

ColorTexture2DWhite(PlayerOnlyCamera)
STData(PlayerOnlyCamera)
ColorTexture2DWhite(OverlayStatic)
ColorTexture2DWhite(PixelTexture)
uniform vec4 _ScrollSpeed = vec4(5.0, 2.0, 0.0, 0.0);
uniform float _StaticStrength = 0.5;
// HDR properties are linear in unity
uniform vec4 _PlayerColour = vec4(0.0, 1.0, 0.006896496, 0.0);
uniform float _GlitchTiling = 0.0;
uniform float _Smoothness = 0.0;
uniform vec4 _Backgroundcolour : source_color = vec4(0.4117647, 0.4117647, 0.4117647, 0.0);
// unity applies this to the UVs of the whole surface shader
uniform vec4 _texcoord_ST = vec4(1.0, 1.0, 0.0, 0.0);
uniform vec4 _Resolution = vec4(1.0, 1.0, 0.0, 0.0);

// amplify's contrast node: scales each channel around 0.5 (alpha is kept)
vec4 CalculateContrast(float contrastValue, vec4 colorTarget)
{
    float t = 0.5 * (1.0 - contrastValue);
    return vec4(colorTarget.rgb * contrastValue + t * colorTarget.a, colorTarget.a);
}

void fragment()
{
    vec2 uv = UV * _texcoord_ST.xy + _texcoord_ST.zw;
    vec2 staticUv = uv * _GlitchTiling + TIME * _ScrollSpeed.xy;
    vec4 playerColor = SampleSTTexture(PlayerOnlyCamera, uv);
    vec4 staticColor = CalculateContrast(_StaticStrength, SampleTexture(OverlayStatic, staticUv));

    // color burn, then lighten
    vec4 burned = saturate(1.0 - (1.0 - staticColor) / playerColor);
    vec4 lightened = saturate(max(burned, _Backgroundcolour));

    vec4 c = _PlayerColour * lightened * SampleTexture(PixelTexture, uv * _Resolution.xy);

    EMISSION = c.rgb;
    PBSKeepBackFaceNormal
    PBSLighting l = PBSResolveLighting(c.rgb, vec4(0.0, 0.0, 0.0, _Smoothness));
    PBSApplyLighting(l);
}
