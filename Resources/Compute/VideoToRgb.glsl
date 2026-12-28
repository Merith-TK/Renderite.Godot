#[compute]
#version 450

// converts a picture as videos store it (brightness, and two color planes with half the size) to RGB. see VideoTexture.cs
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0) uniform sampler2D y_plane;
layout(set = 0, binding = 1) uniform sampler2D u_plane;
layout(set = 0, binding = 2) uniform sampler2D v_plane;
layout(rgba8, set = 0, binding = 3) uniform restrict writeonly image2D result;

layout(push_constant, std430) uniform Parameters
{
    // position in the source = origin + x * step_x + y * step_y, in pixels. turns the picture
    ivec2 origin;
    ivec2 step_x;
    ivec2 step_y;
    ivec2 size;
    // red from v, green from u, green from v, blue from u
    vec4 color;
    float offset;
    float scale;
    // the planes are wider than the picture, this is where the last color of a row is
    float last_u;
    float padding;
}
parameters;

void main()
{
    ivec2 target = ivec2(gl_GlobalInvocationID.xy);
    if (any(greaterThanEqual(target, parameters.size))) return;
    ivec2 source = parameters.origin + target.x * parameters.step_x + target.y * parameters.step_y;

    float y = (texelFetch(y_plane, source, 0).r - parameters.offset) * parameters.scale;
    vec2 uv = (vec2(source) + 0.5) * 0.5 / vec2(textureSize(u_plane, 0));
    uv.x = min(uv.x, parameters.last_u);
    float u = textureLod(u_plane, uv, 0.0).r - 128.0 / 255.0;
    float v = textureLod(v_plane, uv, 0.0).r - 128.0 / 255.0;

    vec3 color = vec3(y + parameters.color.x * v, y - parameters.color.y * u - parameters.color.z * v, y + parameters.color.w * u);
    imageStore(result, target, vec4(clamp(color, 0.0, 1.0), 1.0));
}
