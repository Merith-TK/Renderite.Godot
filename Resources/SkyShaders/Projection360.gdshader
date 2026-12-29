shader_type sky;
// Projection360 as a skybox, see SkyboxManager.cs. Unity draws the material on a sphere around the camera then
//TODO: the projections _NORMAL and _PERSPECTIVE depend on that sphere, they look like _VIEW here. blend modes and the texture for
// the right eye are ignored
#include "res://Resources/ShaderIncs/ResoniteTextureHelpers.gdshaderinc"
#include "res://Resources/ShaderIncs/ResoniteProjection360.gdshaderinc"

void sky()
{
    bool clipped;
    // godot's world is mirrored on x
    vec4 c = ProjectDirection(normalize(EYEDIR * vec3(1.0, -1.0, -1.0)), 1.0, false, clipped);
    COLOR = clipped ? vec3(0.0) : c.rgb;
}
