#[vertex]
#version 450

// Draws the splats that SplatView.glsl calculated, nearest first, to a texture of their own
struct View
{
    vec4 position;
    vec4 axes;
    uint color_rg;
    uint color_ba;
};
layout(set = 0, binding = 0, std430) restrict readonly buffer Views { View views[]; };
layout(set = 0, binding = 1, std430) restrict readonly buffer Order { uvec2 order[]; };

layout(location = 0) out vec2 corner;
layout(location = 1) flat out vec4 color;

const vec2 CORNERS[6] = vec2[](vec2(-2, -2), vec2(2, -2), vec2(-2, 2), vec2(2, -2), vec2(2, 2), vec2(-2, 2));

void main()
{
    View view = views[order[gl_VertexIndex / 6].y];
    corner = CORNERS[gl_VertexIndex % 6];
    color = vec4(unpackHalf2x16(view.color_rg), unpackHalf2x16(view.color_ba));
    gl_Position = view.position;
    gl_Position.xy += (view.axes.xy * corner.x + view.axes.zw * corner.y) * view.position.w;
}

#[fragment]
#version 450

layout(location = 0) in vec2 corner;
layout(location = 1) flat in vec4 color;
layout(location = 0) out vec4 result;

void main()
{
    float alpha = clamp(exp(-dot(corner, corner)) * color.a, 0.0, 1.0);
    if (alpha < 1.0 / 255.0) discard;
    result = vec4(color.rgb * alpha, alpha);
}
