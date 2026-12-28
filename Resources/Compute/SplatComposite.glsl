#[vertex]
#version 450

// Puts the finished picture of all splats onto the scene
void main()
{
    gl_Position = vec4(gl_VertexIndex == 1 ? 3.0 : -1.0, gl_VertexIndex == 2 ? 3.0 : -1.0, 0.0, 1.0);
}

#[fragment]
#version 450

// the stencil test also removes the marks of SplatMarks.cs, which it wouldn't do for discarded pixels
layout(early_fragment_tests) in;
layout(set = 0, binding = 0) uniform sampler2D splats;
layout(location = 0) out vec4 result;

void main()
{
    vec4 color = texelFetch(splats, ivec2(gl_FragCoord.xy), 0);
    if (color.a <= 0.0) discard;
    // splats are blended in sRGB. unity uses this approximation, and makes them a bit more opaque
    result.rgb = color.rgb * (color.rgb * (color.rgb * 0.305306 + 0.682171) + 0.012523);
    result.a = min(color.a * 1.5, 1.0);
}
