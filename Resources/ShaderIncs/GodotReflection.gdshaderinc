#ifndef GODOT_REFLECTION_INCLUDED
#define GODOT_REFLECTION_INCLUDED
// How strongly godot reflects the environment, for shaders that have to match unity's reflections.
// godot (scene_forward_clustered.glsl): reflection = environment * horizon^2 * energyCompensation * ((f90 - f0) * x + f0 * y),
// with x and y from a lookup table shaders can't read, energyCompensation = 1 + f0 * (1 / y - 1) and f90 = min(50 * f0, 1)

// godot's table (the split sum integral of GGX): rows are roughness 0 to 1, columns sqrt(ndv) 0 to 1
const vec2 GODOT_REFLECTION_TABLE[81] = {
    vec2(0.8961, 0.9141), vec2(0.9209, 0.9976), vec2(0.7238, 0.9999), vec2(0.4687, 1.0000), vec2(0.2373, 1.0000), vec2(0.0840, 1.0000), vec2(0.0160, 1.0000), vec2(0.0007, 1.0000), vec2(0.0000, 1.0000),
    vec2(0.7763, 0.9858), vec2(0.7148, 0.8888), vec2(0.6638, 0.9637), vec2(0.4552, 0.9926), vec2(0.2348, 0.9978), vec2(0.0841, 0.9992), vec2(0.0163, 0.9997), vec2(0.0008, 0.9999), vec2(0.0000, 0.9998),
    vec2(0.5084, 0.9906), vec2(0.4867, 0.9461), vec2(0.4314, 0.8878), vec2(0.3423, 0.9192), vec2(0.2035, 0.9627), vec2(0.0809, 0.9832), vec2(0.0177, 0.9903), vec2(0.0012, 0.9942), vec2(0.0000, 0.9958),
    vec2(0.3127, 0.9914), vec2(0.3005, 0.9690), vec2(0.2639, 0.9151), vec2(0.2079, 0.8788), vec2(0.1367, 0.8867), vec2(0.0648, 0.9208), vec2(0.0180, 0.9495), vec2(0.0019, 0.9661), vec2(0.0000, 0.9757),
    vec2(0.1915, 0.9916), vec2(0.1830, 0.9742), vec2(0.1581, 0.9255), vec2(0.1218, 0.8656), vec2(0.0809, 0.8392), vec2(0.0422, 0.8436), vec2(0.0146, 0.8667), vec2(0.0023, 0.8936), vec2(0.0000, 0.9159),
    vec2(0.1215, 0.9915), vec2(0.1149, 0.9715), vec2(0.0965, 0.9119), vec2(0.0722, 0.8482), vec2(0.0470, 0.7995), vec2(0.0252, 0.7700), vec2(0.0098, 0.7635), vec2(0.0020, 0.7745), vec2(0.0000, 0.7957),
    vec2(0.0819, 0.9913), vec2(0.0763, 0.9639), vec2(0.0617, 0.8854), vec2(0.0444, 0.8128), vec2(0.0279, 0.7446), vec2(0.0148, 0.6901), vec2(0.0060, 0.6523), vec2(0.0014, 0.6321), vec2(0.0000, 0.6270),
    vec2(0.0594, 0.9910), vec2(0.0541, 0.9528), vec2(0.0417, 0.8558), vec2(0.0285, 0.7631), vec2(0.0172, 0.6749), vec2(0.0088, 0.5992), vec2(0.0035, 0.5371), vec2(0.0009, 0.4886), vec2(0.0000, 0.4522),
    vec2(0.0463, 0.9905), vec2(0.0409, 0.9389), vec2(0.0297, 0.8217), vec2(0.0191, 0.7058), vec2(0.0109, 0.5974), vec2(0.0053, 0.5040), vec2(0.0021, 0.4254), vec2(0.0006, 0.3603), vec2(0.0000, 0.3070)
};

vec2 GodotReflectionTable(float roughness, float ndv)
{
    vec2 p = clamp(vec2(sqrt(clamp(ndv, 0.0, 1.0)), roughness), 0.0, 1.0) * 8.0;
    ivec2 i = min(ivec2(p), ivec2(7));
    p -= vec2(i);
    int index = i.y * 9 + i.x;
    return mix(mix(GODOT_REFLECTION_TABLE[index], GODOT_REFLECTION_TABLE[index + 1], p.x),
        mix(GODOT_REFLECTION_TABLE[index + 9], GODOT_REFLECTION_TABLE[index + 10], p.x), p.y);
}

// Finds the f0 that makes godot reflect the wanted fraction of the environment.
// ndv: dot(normal, view), negative for surfaces facing away
// reflected: the fraction that is actually reached, it can't be when the horizon fade hides the reflection
// slope: how much the reflection changes with f0 there
float GodotReflectionF0(float roughness, float ndv, float wanted, out float reflected, out float slope)
{
    vec2 table = GodotReflectionTable(roughness, ndv);
    float horizon = min(1.0 + mix(ndv, 1.0, roughness * roughness), 1.0);
    horizon *= horizon;
    wanted /= max(horizon, 1e-3);

    // (1 + k * f0) * (table.x + s * f0) = wanted
    float k = 1.0 / table.y - 1.0;
    float s = table.y - table.x;
    float limit = (1.0 + k * 0.02) * (table.x + s * 0.02);
    float f0;
    if (wanted < limit) f0 = 0.02 * wanted / limit; // f90 is below 1
    else
    {
        float b = s + k * table.x;
        f0 = 2.0 * (wanted - table.x) / (b + sqrt(b * b + 4.0 * k * s * (wanted - table.x)));
    }
    float f90 = min(50.0 * f0, 1.0);
    reflected = horizon * (1.0 + k * f0) * (table.x * (f90 - f0) + table.y * f0);
    slope = horizon * ((1.0 + k * f0) * s + k * (table.x * (f90 - f0) + table.y * f0));
    return f0;
}

#endif
