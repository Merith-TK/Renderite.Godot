#[compute]
#version 450

// Decodes gaussian splats and calculates where they are on the screen, how large, and in which color. Writes a sorting key for each,
// nearest first. The projection is the one from "3D Gaussian Splatting for Real-Time Radiance Field Rendering" (Kerbl et al.),
// with the limits of resonite's unity renderer. See SplatDrawing.cs
layout(local_size_x = 256) in;

// what the host sent, see GaussianSplatAsset.cs
layout(set = 0, binding = 0, std430) restrict readonly buffer Positions { uint positions[]; };
layout(set = 0, binding = 1, std430) restrict readonly buffer Rotations { uint rotations[]; };
layout(set = 0, binding = 2, std430) restrict readonly buffer Scales { uint scales[]; };
layout(set = 0, binding = 3, std430) restrict readonly buffer Colors { uint colors[]; };
layout(set = 0, binding = 4, std430) restrict readonly buffer Alphas { float alphas[]; };
layout(set = 0, binding = 5, std430) restrict readonly buffer Harmonics { uint harmonics[]; };

// the range of the values of 256 splats, minimum and maximum next to each other
struct Chunk
{
    uint color[4]; // halves
    float position[6];
    uint scale[3]; // halves
    uint harmonics[3]; // halves
};
layout(set = 0, binding = 6, std430) restrict readonly buffer Chunks { Chunk chunks[]; };
layout(set = 0, binding = 7) uniform sampler2D color_texture;

layout(set = 1, binding = 0, std140) uniform Parameters
{
    mat4 view_from_object;
    mat4 clip_from_view;
    vec3 camera_position; // relative to the object
    uint splat_count;
    vec2 screen_size;
    float size_scale;
    float opacity_scale;
    int position_format;
    int rotation_format;
    int scale_format;
    int color_format;
    int harmonics_format;
    int harmonics_indexes; // offset in bytes
    int chunk_count;
    int harmonics_order;
    int harmonics_only;
    int color_stride; // numbers per splat, for colors that aren't encoded
};

struct View
{
    vec4 position;
    vec4 axes; // in clip space, for w = 1
    uint color_rg;
    uint color_ba;
};
layout(set = 1, binding = 1, std430) restrict writeonly buffer Views { View views[]; };
layout(set = 1, binding = 2, std430) restrict writeonly buffer Keys { uvec2 keys[]; };
// for an indirect draw call
layout(set = 1, binding = 3, std430) restrict buffer Arguments { uint vertex_count; uint instance_count; uint first_vertex; uint first_instance; };

const int FLOAT32 = 0;
const int NORM16 = 1;
const int NORM11 = 2;
const int COLOR_FLOAT16 = 1;
const int COLOR_NORM8 = 2;
const int COLOR_TEXTURE = 3;
const int HARMONICS_FLOAT16 = 0;
const int HARMONICS_NORM11 = 1;
const int HARMONICS_NORM6 = 2;
const int HARMONICS_CLUSTERED = 3;

const float SH0 = 0.28209479;

vec3 unpack11(uint v) { return vec3(v & 0x7FFu, (v >> 11) & 0x3FFu, v >> 21) / vec3(2047.0, 1023.0, 2047.0); }
vec3 unpack655(uint v) { return vec3(v & 0x3Fu, (v >> 6) & 0x1Fu, (v >> 11) & 0x1Fu) / vec3(63.0, 31.0, 31.0); }
vec3 unpack565(uint v) { return vec3(v & 0x1Fu, (v >> 5) & 0x3Fu, (v >> 11) & 0x1Fu) / vec3(31.0, 63.0, 31.0); }
uint half_word(uint v, uint index) { return (index & 1u) == 0u ? v & 0xFFFFu : v >> 16; }
vec3 unpack16(uint a, uint b, uint index)
{
    return ((index & 1u) == 0u ? vec3(a & 0xFFFFu, a >> 16, b & 0xFFFFu) : vec3(a >> 16, b & 0xFFFFu, b >> 16)) / 65535.0;
}

// buffers can't be parameters
#define READ_VECTOR(name, data) \
    vec3 name(uint index, int format) \
    { \
        if (format == FLOAT32) return uintBitsToFloat(uvec3(data[index * 3], data[index * 3 + 1], data[index * 3 + 2])); \
        if (format == NORM16) return unpack16(data[index * 3 / 2], data[index * 3 / 2 + 1], index); \
        if (format == NORM11) return unpack11(data[index]); \
        return unpack655(half_word(data[index / 2], index)); \
    }
READ_VECTOR(read_position, positions)
READ_VECTOR(read_scale, scales)

vec4 read_rotation(uint index)
{
    if (rotation_format < 0)
        return uintBitsToFloat(uvec4(rotations[index * 4], rotations[index * 4 + 1], rotations[index * 4 + 2], rotations[index * 4 + 3]));
    // the largest number is left out
    uint v = rotations[index];
    vec3 rest = vec3(v & 0x3FFu, (v >> 10) & 0x3FFu, (v >> 20) & 0x3FFu) * (sqrt(2.0) / 1023.0) - sqrt(0.5);
    float largest = sqrt(1.0 - min(dot(rest, rest), 1.0));
    switch (v >> 30)
    {
        case 0u: return vec4(largest, rest);
        case 1u: return vec4(rest.x, largest, rest.yz);
        case 2u: return vec4(rest.xy, largest, rest.z);
        default: return vec4(rest, largest);
    }
}

ivec2 texture_position(uint index)
{
    // blocks of 16x16 in rows, in Z-order inside
    uint x = 0u, y = 0u;
    for (uint i = 0u; i < 4u; i++)
    {
        x |= (index >> (i * 2u) & 1u) << i;
        y |= (index >> (i * 2u + 1u) & 1u) << i;
    }
    uint block = index >> 8;
    return ivec2((block & 127u) * 16u + x, (block >> 7) * 16u + y);
}

// rgb is the first spherical harmonic
vec4 read_color(uint index)
{
    if (color_format < 0)
    {
        uint at = index * color_stride;
        return vec4(uintBitsToFloat(uvec3(colors[at], colors[at + 1], colors[at + 2])), alphas[index]);
    }
    if (color_format == COLOR_FLOAT16) return vec4(unpackHalf2x16(colors[index * 2]), unpackHalf2x16(colors[index * 2 + 1]));
    if (color_format == COLOR_NORM8) return unpackUnorm4x8(colors[index]);
    if (color_format == COLOR_TEXTURE)
    {
        vec4 color = texelFetch(color_texture, texture_position(index), 0);
        return vec4((color.rgb - 0.5) / SH0, color.a);
    }
    return uintBitsToFloat(uvec4(colors[index * 4], colors[index * 4 + 1], colors[index * 4 + 2], colors[index * 4 + 3]));
}

float read_half(uint index) { return unpackHalf2x16(half_word(harmonics[index / 2], index)).x; }

/// number: 1 to 15
vec3 read_harmonic(uint index, uint number)
{
    if (harmonics_format < 0)
    {
        if (int(number * 3u) >= color_stride) return vec3(0.0);
        uint at = index * color_stride + number * 3u;
        return uintBitsToFloat(uvec3(colors[at], colors[at + 1], colors[at + 2]));
    }
    if (harmonics_format == HARMONICS_NORM11) return unpack11(harmonics[index * 15u + number - 1u]);
    if (harmonics_format == HARMONICS_NORM6)
    {
        uint at = index * 16u + number - 1u;
        return unpack565(half_word(harmonics[at / 2u], at));
    }
    uint at = index * 48u + (number - 1u) * 3u;
    return vec3(read_half(at), read_half(at + 1u), read_half(at + 2u));
}

vec3 shade(uint index, vec3 base, vec3 direction)
{
    vec3 result = vec3(0.5);
    if (harmonics_only == 0) result += base * SH0;
    if (harmonics_order < 1) return max(result, 0.0);

    float x = direction.x, y = direction.y, z = direction.z;
    float xx = x * x, yy = y * y, zz = z * z;
    // the real spherical harmonics
    float weights[15] = float[](
        -0.4886025 * y, 0.4886025 * z, -0.4886025 * x,
        1.0925484 * x * y, -1.0925484 * y * z, 0.3153916 * (2.0 * zz - xx - yy), -1.0925484 * x * z, 0.5462742 * (xx - yy),
        -0.5900436 * y * (3.0 * xx - yy), 2.8906114 * x * y * z, -0.4570458 * y * (4.0 * zz - xx - yy),
        0.3731763 * z * (2.0 * zz - 3.0 * xx - 3.0 * yy),
        -0.4570458 * x * (4.0 * zz - xx - yy), 1.4453057 * z * (xx - yy), -0.5900436 * x * (xx - 3.0 * yy));
    uint count = harmonics_order == 1 ? 3u : harmonics_order == 2 ? 8u : 15u;

    vec3 low = vec3(0.0), range = vec3(1.0);
    uint chunk = index / 256u;
    if ((harmonics_format == HARMONICS_NORM11 || harmonics_format == HARMONICS_NORM6) && int(chunk) < chunk_count)
    {
        vec2 r = unpackHalf2x16(chunks[chunk].harmonics[0]), g = unpackHalf2x16(chunks[chunk].harmonics[1]), b = unpackHalf2x16(chunks[chunk].harmonics[2]);
        low = vec3(r.x, g.x, b.x);
        range = vec3(r.y, g.y, b.y) - low;
    }
    // many splats share the same ones
    if (harmonics_format >= HARMONICS_CLUSTERED)
    {
        uint at = uint(harmonics_indexes) / 2u + index;
        index = half_word(harmonics[at / 2u], at);
    }
    for (uint i = 0u; i < count; i++) result += (low + read_harmonic(index, i + 1u) * range) * weights[i];
    return max(result, 0.0);
}

void hide(uint index)
{
    keys[index] = uvec2(0x3FFFFFFFu, index);
    views[index].position = vec4(0.0);
}

void main()
{
    uint index = gl_GlobalInvocationID.x;
    if (index >= splat_count) return;

    vec3 position = read_position(index, position_format);
    uint chunk = index / 256u;
    bool in_chunk = int(chunk) < chunk_count;
    if (position_format > 0 && in_chunk)
    {
        float range[6] = chunks[chunk].position;
        position = mix(vec3(range[0], range[2], range[4]), vec3(range[1], range[3], range[5]), position);
    }

    vec3 view = (view_from_object * vec4(position, 1.0)).xyz;
    vec4 clip = clip_from_view * vec4(view, 1.0);
    if (!(clip.w > 0.0))
    {
        hide(index);
        return;
    }

    vec4 color = read_color(index);
    if (color_format == COLOR_NORM8 && in_chunk)
    {
        uint range[4] = chunks[chunk].color;
        vec2 r = unpackHalf2x16(range[0]), g = unpackHalf2x16(range[1]), b = unpackHalf2x16(range[2]), a = unpackHalf2x16(range[3]);
        color = mix(vec4(r.x, g.x, b.x, a.x), vec4(r.y, g.y, b.y, a.y), color);
        // stored with more precision close to 0 and 1
        float centered = color.a - 0.5;
        color.a = 0.5 + sign(centered) * sqrt(abs(centered) * 0.5);
    }
    color.a *= opacity_scale;

    vec3 scale = read_scale(index, scale_format);
    if (scale_format > 0 && in_chunk)
    {
        uint range[3] = chunks[chunk].scale;
        vec2 x = unpackHalf2x16(range[0]), y = unpackHalf2x16(range[1]), z = unpackHalf2x16(range[2]);
        scale = mix(vec3(x.x, y.x, z.x), vec3(x.y, y.y, z.y), scale);
        // the 8th root is stored
        scale *= scale;
        scale *= scale;
        scale *= scale;
    }
    scale *= size_scale;

    vec4 q = read_rotation(index);
    vec3 q2 = q.xyz * 2.0;
    vec3 squares = q.xyz * q2;
    vec3 mixed = vec3(q.x * q2.y, q.x * q2.z, q.y * q2.z); // xy, xz, yz
    vec3 real = q.w * q2;
    mat3 rotation = mat3(
        1.0 - squares.y - squares.z, mixed.x + real.z, mixed.y - real.y,
        mixed.x - real.z, 1.0 - squares.x - squares.z, mixed.z + real.x,
        mixed.y + real.y, mixed.z - real.x, 1.0 - squares.x - squares.y);

    // the derivatives of the position on the screen (in pixels), limited like in unity for splats far outside of the view
    vec4 row_x = vec4(clip_from_view[0].x, clip_from_view[1].x, clip_from_view[2].x, clip_from_view[3].x);
    vec4 row_y = vec4(clip_from_view[0].y, clip_from_view[1].y, clip_from_view[2].y, clip_from_view[3].y);
    vec4 row_w = vec4(clip_from_view[0].w, clip_from_view[1].w, clip_from_view[2].w, clip_from_view[3].w);
    vec2 limit = vec2(1.3, 1.3 * screen_size.x / screen_size.y);
    float divisor = clip.w;
    // unity uses the formula for perspective with orthographic cameras too, so there splats get smaller with the distance
    // although their positions are right
    if (row_w.w != 0.0)
    {
        row_w.xyz = vec3(0.0, 0.0, -1.0);
        divisor = -view.z;
    }
    vec2 screen = clamp(clip.xy / divisor, -limit, limit);
    mat3 linear = mat3(view_from_object) * rotation;
    vec3 dx = ((row_x.xyz - screen.x * row_w.xyz) * linear) * scale * (screen_size.x * 0.5 / divisor);
    vec3 dy = ((row_y.xyz - screen.y * row_w.xyz) * linear) * scale * (screen_size.y * 0.5 / divisor);

    // the covariance on the screen, slightly larger so thin splats don't fall between pixels
    float a = dot(dx, dx) + 0.3;
    float b = dot(dx, dy);
    float d = dot(dy, dy) + 0.3;
    float middle = (a + d) * 0.5;
    float radius = length(vec2((a - d) * 0.5, b));
    vec2 lengths = min(sqrt(2.0 * vec2(middle + radius, max(middle - radius, 0.1))), 4096.0);
    vec2 direction = vec2(b, middle + radius - a);
    // unity divides by zero here for splats that are exactly round or aligned, and doesn't draw them
    direction = dot(direction, direction) > 1e-20 ? normalize(direction) : a >= d ? vec2(1.0, 0.0) : vec2(0.0, 1.0);

    vec2 extent = lengths.x * abs(direction) + lengths.y * abs(direction.yx);
    vec2 edge = abs(clip.xy) - clip.w * (1.0 + extent * 4.0 / screen_size);
    if (color.a * 255.0 < 1.0 || edge.x > 0.0 || edge.y > 0.0 || clip.z < 0.0 || clip.z > clip.w || isnan(lengths.x))
    {
        hide(index);
        return;
    }

    vec3 rgb = shade(index, color.rgb, normalize(position - camera_position));

    views[index].position = clip;
    views[index].axes = vec4(direction * lengths.x, vec2(direction.y, -direction.x) * lengths.y) * 2.0 / screen_size.xyxy;
    views[index].color_rg = packHalf2x16(rgb.rg);
    views[index].color_ba = packHalf2x16(vec2(rgb.b, min(color.a, 65000.0)));
    // the bits of positive floats are in the same order as their values. orthographic cameras can have negative ones
    uint depth = floatBitsToUint(-view.z);
    keys[index] = uvec2((view.z > 0.0 ? ~depth : depth | 0x80000000u) >> 2, index);
    atomicAdd(vertex_count, 6u);
}
