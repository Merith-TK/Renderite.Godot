shader_type spatial;
// Port of CubemapProjection.shader: unwraps a cubemap onto the mesh's UVs as an equirectangular image, rotated by _Rotation
// (FLIP mirrors the direction)
// NOTE: TextureManager doesn't upload cubemaps yet, so this samples nothing (black) for now, same as Projection360's
// cubemap modes
render_mode unshaded;

#include "res://Resources/ShaderIncs/ResoniteIncludes.gdshaderinc"

uniform samplerCube _Cube_Linear : source_color, filter_linear_mipmap;
uniform mat4 _Rotation = mat4(1.0);

void fragment()
{
    // convert UV coordinates to directional vector using equirectangular projection
    float hAngle = UV.x * 6.283185307;
    float vAngle = ((1.0 - UV.y) - 0.5) * 3.14159265359;

    // unity's row major float3x3 rotations about x, then y, applied to (0, 0, 1)
    vec3 dir = vec3(0.0, -sin(vAngle), cos(vAngle));
    dir = vec3(cos(hAngle) * dir.x + sin(hAngle) * dir.z, dir.y, -sin(hAngle) * dir.x + cos(hAngle) * dir.z);

    // assumes the matrix arrives in the same layout as unity's mul((float3x3)_Rotation, dir).
    // if the projection rotates the wrong way, the matrix is transposed
    dir = mat3(_Rotation) * dir;

#ifdef FLIP
    dir *= -1.0;
#endif

    // unity space direction, like Projection360. whether the faces need mirroring depends on how cubemaps end up uploaded
    ALBEDO = texture(_Cube_Linear, dir).rgb;
}
