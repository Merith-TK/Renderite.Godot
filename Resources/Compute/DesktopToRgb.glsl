#[compute]
#version 450

// copies the changed rows of a display from a buffer to a texture. see DesktopManager.cs
layout(local_size_x = 8, local_size_y = 8, local_size_z = 1) in;

layout(set = 0, binding = 0, std430) readonly buffer Pixels
{
    uint pixels[];
};
layout(rgba8, set = 0, binding = 1) uniform restrict writeonly image2D result;

layout(push_constant, std430) uniform Parameters
{
    uvec2 size;
    uint row_length;
    uint first_row;
}
parameters;

void main()
{
    uvec2 target = uvec2(gl_GlobalInvocationID.x, gl_GlobalInvocationID.y + parameters.first_row);
    if (any(greaterThanEqual(target, parameters.size))) return;
    vec4 color = unpackUnorm4x8(pixels[target.y * parameters.row_length + target.x]);
    imageStore(result, ivec2(target), vec4(color.bgr, 1.0));
}
