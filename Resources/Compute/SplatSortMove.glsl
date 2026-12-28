#[compute]
#version 450

// Third part of a pass of the sort: moves everything to where the sums say. Elements with the same digit keep their order, that's
// needed for the passes after the first one. See SplatSorter.cs
layout(local_size_x = 256) in;

const uint DIGITS = 64;
const uint BLOCK = 1024;
const uint WORDS = BLOCK / 32;

layout(set = 0, binding = 0, std430) restrict readonly buffer Source { uvec2 source[]; };
layout(set = 0, binding = 1, std430) restrict writeonly buffer Destination { uvec2 destination[]; };
layout(set = 0, binding = 2, std430) restrict readonly buffer Counts { uint counts[]; };

layout(push_constant, std430) uniform Parameters { uint count; uint blocks; uint shift; uint padding; };

// for each digit, a bit for each element in the block that has it
shared uint members[DIGITS * WORDS];

void main()
{
    for (uint i = gl_LocalInvocationIndex; i < DIGITS * WORDS; i += 256) members[i] = 0;
    barrier();

    uint first = gl_WorkGroupID.x * BLOCK;
    uvec2 elements[BLOCK / 256];
    for (uint i = 0; i < BLOCK / 256; i++)
    {
        uint at = gl_LocalInvocationIndex + i * 256;
        if (first + at >= count) break;
        elements[i] = source[first + at];
        uint digit = elements[i].x >> shift & (DIGITS - 1);
        atomicOr(members[digit * WORDS + at / 32], 1u << (at % 32));
    }
    barrier();

    for (uint i = 0; i < BLOCK / 256; i++)
    {
        uint at = gl_LocalInvocationIndex + i * 256;
        if (first + at >= count) break;
        uint digit = elements[i].x >> shift & (DIGITS - 1);
        uint before = bitCount(members[digit * WORDS + at / 32] & ((1u << (at % 32)) - 1));
        for (uint word = 0; word < at / 32; word++) before += bitCount(members[digit * WORDS + word]);
        destination[counts[digit * blocks + gl_WorkGroupID.x] + before] = elements[i];
    }
}
