#[compute]
#version 450

// First part of a pass of the sort: how often each digit occurs in each block. See SplatSorter.cs
layout(local_size_x = 256) in;

const uint DIGITS = 64;
const uint BLOCK = 1024;

layout(set = 0, binding = 0, std430) restrict readonly buffer Source { uvec2 source[]; };
layout(set = 0, binding = 1, std430) restrict writeonly buffer Destination { uvec2 destination[]; };
layout(set = 0, binding = 2, std430) restrict buffer Counts { uint counts[]; };

layout(push_constant, std430) uniform Parameters { uint count; uint blocks; uint shift; uint padding; };

shared uint digits[DIGITS];

void main()
{
    if (gl_LocalInvocationIndex < DIGITS) digits[gl_LocalInvocationIndex] = 0;
    barrier();
    uint first = gl_WorkGroupID.x * BLOCK;
    for (uint i = gl_LocalInvocationIndex; i < BLOCK; i += 256)
        if (first + i < count) atomicAdd(digits[source[first + i].x >> shift & (DIGITS - 1)], 1);
    barrier();
    if (gl_LocalInvocationIndex < DIGITS) counts[gl_LocalInvocationIndex * blocks + gl_WorkGroupID.x] = digits[gl_LocalInvocationIndex];
}
