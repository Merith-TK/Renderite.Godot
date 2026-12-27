shader_type spatial;
render_mode unshaded;

// Port of Common/Matcap.shader
// samples a matcap texture with the view space normal
#include "res://Resources/ShaderIncs/ResoniteBlendMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteCullMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZTestMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteZWriteMode.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"
#include "res://Resources/ShaderIncs/ResonitePBS.gdshaderinc"

ColorTexture2DWhite(MainTex)
MapTexture2D(NormalMap)
STData(NormalMap)

uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

void fragment()
{
    vec3 n = NORMAL;
    #ifdef _NORMALMAP
    n = TangentToViewNormal(UnpackScaleNormal(SampleSTTexture(NormalMap, UV), 1.0));
    #endif

    // godot's view space is unity's with X flipped (see UnitySpace)
    vec3 unityViewNormal = UnitySpace(n);
    vec4 col = SampleTexture(MainTex, unityViewNormal.xy * 0.5 + 0.5);

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
