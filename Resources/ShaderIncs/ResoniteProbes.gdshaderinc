// Unity's reflection probes and ambient light, ReflectionProbes.cs picks the probes for each object. Godot's own probes aren't used, they
// can't have a given cubemap
#ifndef RESONITE_PROBES
#define RESONITE_PROBES

// how many probes there are. -1 uses godot's sky instead, which is how it is outside of the game (ShaderJudge)
uniform int renderite_probe_count = -1;
// the cubemaps are in unity's space. smaller mips are for rougher surfaces
uniform samplerCube renderite_probe0 : filter_linear_mipmap, repeat_disable, hint_default_black;
uniform samplerCube renderite_probe1 : filter_linear_mipmap, repeat_disable, hint_default_black;
uniform samplerCube renderite_probe2 : filter_linear_mipmap, repeat_disable, hint_default_black;
uniform samplerCube renderite_probe3 : filter_linear_mipmap, repeat_disable, hint_default_black;
// columns, in godot's space: start of the box and how much of this probe is used, end of the box and brightness, position and whether
// it's projected onto the box, then whether the texture is sRGB encoded, whether that amount is used instead of one per pixel, blend distance
uniform mat4 renderite_probe0_data;
uniform mat4 renderite_probe1_data;
uniform mat4 renderite_probe2_data;
uniform mat4 renderite_probe3_data;
#if defined(PBS_TRANSPARENT) || defined(PROBES_PER_OBJECT)
// only tells the renderer that unity doesn't use deferred rendering for this shader
uniform bool renderite_probes_per_object = true;
#endif

// the ambient light for a direction n is dot(n, matrix * n) for each color, with n.w = 1
global uniform mat4 renderite_ambient_r;
global uniform mat4 renderite_ambient_g;
global uniform mat4 renderite_ambient_b;

vec3 _SampleProbe(samplerCube probe, mat4 data, vec3 position, vec3 direction, float level)
{
    if (data[2].w > 0.5)
    {
        // where the reflected ray leaves the box, seen from the center (BoxProjectedCubemapDirection)
        vec3 d = normalize(direction);
        // unity's deferred rendering uses a larger box, which includes everything that the probe is blended on
        float extra = data[3].y > 0.5 ? 0.0 : data[3].z;
        vec3 distances = mix((data[0].xyz - extra - position) / d, (data[1].xyz + extra - position) / d, greaterThan(d, vec3(0.0)));
        direction = position - data[2].xyz + d * min(distances.x, min(distances.y, distances.z));
    }
    vec3 color = textureLod(probe, direction * vec3(-1.0, 1.0, 1.0), level).rgb;
    if (data[3].x > 0.5) color = mix(pow((max(color, vec3(0.0)) + 0.055) / 1.055, vec3(2.4)), color / 12.92, lessThan(color, vec3(0.04045)));
    return color * data[1].w;
}

// how much a probe hides the ones after it
float _ProbeWeight(mat4 data, vec3 position)
{
    if (data[3].y > 0.5) return data[0].w;
    float distance_outside = length(max(max(data[0].xyz - position, position - data[1].xyz), vec3(0.0)));
    return distance_outside <= 0.0 ? 1.0 : clamp(1.0 - distance_outside / max(data[3].z, 1e-5), 0.0, 1.0);
}
void _AddProbe(samplerCube probe, mat4 data, vec3 position, vec3 direction, float level, inout vec4 color)
{
    float weight = _ProbeWeight(data, position) * color.a;
    if (weight <= 0.0) return;
    color.rgb += _SampleProbe(probe, data, position, direction, level) * weight;
    color.a -= weight;
}

// everything is in godot's world space, roughness is unity's perceptual roughness
vec3 ProbeReflection(vec3 position, vec3 direction, float roughness)
{
    float level = roughness * (1.7 - 0.7 * roughness) * 6.0; // UNITY_SPECCUBE_LOD_STEPS
    vec4 color = vec4(0.0, 0.0, 0.0, 1.0); // a is what's left for the other probes
    if (renderite_probe_count > 0) _AddProbe(renderite_probe0, renderite_probe0_data, position, direction, level, color);
    if (renderite_probe_count > 1) _AddProbe(renderite_probe1, renderite_probe1_data, position, direction, level, color);
    if (renderite_probe_count > 2) _AddProbe(renderite_probe2, renderite_probe2_data, position, direction, level, color);
    if (renderite_probe_count > 3) _AddProbe(renderite_probe3, renderite_probe3_data, position, direction, level, color);
    return color.rgb;
}

vec3 AmbientLight(vec3 normal)
{
    vec4 n = vec4(normal, 1.0);
    return max(vec3(dot(n, renderite_ambient_r * n), dot(n, renderite_ambient_g * n), dot(n, renderite_ambient_b * n)), vec3(0.0));
}

// in fragment(), after ROUGHNESS has been set. both normals are in view space. like in unity there are no reflections in the pictures for probes,
// those cameras can be recognized by a layer (TransformNode.ProbeCameraMask)
#define ApplyProbes(reflection_normal, ambient_normal) \
    if (renderite_probe_count >= 0) \
    { \
        vec3 probe_direction = (INV_VIEW_MATRIX * vec4(reflect(-VIEW, reflection_normal), 0.0)).xyz; \
        RADIANCE = vec4((CAMERA_VISIBLE_LAYERS & 0x80000000u) != 0u ? vec3(0.0) : ProbeReflection((INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz, probe_direction, ROUGHNESS), 1.0); \
        IRRADIANCE = vec4(AmbientLight((INV_VIEW_MATRIX * vec4(ambient_normal, 0.0)).xyz), 1.0); \
    }

#endif
