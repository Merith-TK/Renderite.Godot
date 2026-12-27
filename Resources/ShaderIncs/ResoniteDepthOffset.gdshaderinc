// Emulates unity's Offset[_OffsetFactor],[_OffsetUnits] (glPolygonOffset), which godot doesn't have. It keeps surfaces that lie
// on each other from z-fighting, negative values are closer to the camera.
//
// Writing the depth turns off early depth tests, so DEPTH_OFFSET is only defined for materials that have an offset
// (MaterialInstance.UpdateDepthOffset). It's done per pixel because the vertex shader doesn't know the slope of the triangle.
//
// Include this in any shader whose unity source has an Offset, and call ApplyDepthOffset at the start of fragment(), before
// anything that can discard or return.

uniform float _OffsetFactor = 0.0;
uniform float _OffsetUnits = 0.0;

// the same formula as the graphics card's for 32 bit float depth. Reversed because in godot closer is greater
float DepthWithOffset(float depth, float factor, float units)
{
    float slope = max(abs(dFdx(depth)), abs(dFdy(depth)));
    float unit = exp2(floor(log2(max(depth, 1e-30))) - 23.0);
    return clamp(depth - factor * slope - units * unit, 0.0, 1.0);
}

// The discard never happens, but without one godot ignores DEPTH in its depth prepass (uses_shared_shadow_material in
// scene_shader_forward_clustered.h) and then draws nothing, because the depths of the two passes differ
#define WriteDepthWithOffset(factor, units) DEPTH = DepthWithOffset(FRAGCOORD.z, factor, units); if (DEPTH < 0.0) discard;

#ifdef DEPTH_OFFSET
#define ApplyDepthOffset WriteDepthWithOffset(_OffsetFactor, _OffsetUnits)
#else
#define ApplyDepthOffset
#endif
