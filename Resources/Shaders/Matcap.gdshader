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
#include "res://Resources/ShaderIncs/ResoniteDepthOffset.gdshaderinc"

ColorTexture2DWhite(MainTex)
MapTexture2D(NormalMap)
STData(NormalMap)


void fragment()
{
    ApplyDepthOffset
    vec3 n = NORMAL;
    #ifdef _NORMALMAP
    // unity applies the tiling in both the vertex and fragment shader
    n = TangentToViewNormal(UnpackScaleNormal(SampleSTTexture(NormalMap, UV * _NormalMap_ST.xy + _NormalMap_ST.zw), 1.0));
    #endif

    // no UnitySpace here: X points to the right of the screen in both engines' view space
    vec4 col = SampleTexture(MainTex, n.xy * 0.5 + 0.5);

    ALBEDO = col.rgb;
    SetAlpha(col.a);
}
