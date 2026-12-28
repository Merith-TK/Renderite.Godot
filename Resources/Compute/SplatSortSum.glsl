#[compute]
#version 450

// Second part of a pass of the sort: replaces each count with the sum of all counts before it. Large lists are summed up in groups
// of 256, those groups in larger ones and so on (up), and then the sums are handed down again. See SplatSorter.cs
layout(local_size_x = 256) in;

layout(set = 0, binding = 2, std430) restrict buffer Counts { uint counts[]; };

layout(push_constant, std430) uniform Parameters
{
    uint first;
    uint size;
    uint first_parent;
    uint mode; // 0: up, 1: down, 2: down without a parent
};

shared uint sums[256];

void main()
{
    uint i = gl_LocalInvocationIndex;
    uint at = gl_GlobalInvocationID.x;
    uint own = at < size ? counts[first + at] : 0;
    sums[i] = own;
    barrier();
    for (uint step = 1; step < 256; step <<= 1)
    {
        // the sum of the previous half is in its last element
        if ((i & step) != 0) sums[i] += sums[(i & ~(step * 2 - 1)) + step - 1];
        barrier();
    }
    if (mode == 0)
    {
        if (i == 255) counts[first_parent + gl_WorkGroupID.x] = sums[255];
        return;
    }
    uint before = mode == 1 ? counts[first_parent + gl_WorkGroupID.x] : 0;
    if (at < size) counts[first + at] = before + sums[i] - own;
}
