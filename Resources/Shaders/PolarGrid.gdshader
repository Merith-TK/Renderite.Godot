shader_type spatial;
// Port of Special/PolarGrid.shader ("Unlit/PolarGrid"), a debug shader: green rings every 0.01 radius, turning red where
// they get too dense to resolve
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

void fragment()
{
    // shift UV coordinates so they cover -1 to 1 range
    vec2 uv = UV * 2.0 - 1.0;
    float radius = length(uv);

    float refRadius = round(radius * 100.0) / 100.0;
    float dist = abs(radius - refRadius) * 100.0;
    float aaf = fwidth(dist);
    float raaf = fwidth(radius * 100.0);

    dist = 1.0 - smoothstep(0.05 - aaf, 0.05, dist);
    float debug = smoothstep(0.15, 0.25, raaf);
    dist -= debug;

    // unity can output negative values here, which end up black
    ALBEDO = max(vec3(dist * debug, dist * (1.0 - debug), 0.0), vec3(0.0));
}
