// Replaces unity's WireframeShared.cginc geometry shader. Godot has no geometry shaders, so instead MeshInstance renders
// these materials with MeshAsset.GetVariantMesh(MeshVariant.Barycentric), which has a one hot barycentric coordinate per triangle corner in
// CUSTOM3 (in index order, like the geometry shader's p[0], p[1], p[2]).
//
// Distances to the triangle edges are rebuilt per fragment from the barycentrics' derivatives, which is exact since they're
// affine over the triangle:
// - screen space (_SCREENSPACE): the altitude of each corner in pixels is 1 / |screen gradient of its barycentric|.
//   unity measures in _ScreenParams.xy * ndc units, which is 2 units per pixel
// - object space: the barycentrics' world space gradients determine the whole triangle (edge lengths and angles),
//   which is used to replicate geom_objectspace exactly (including its unusual area formula, see below)
//
// Usage: WireframeVertex in vertex(), then WireframeLineLerp(WireframeDistances(world position)) in fragment()
#ifndef RESONITE_WIREFRAME
#define RESONITE_WIREFRAME

uniform float _Thickness = 1.0;

varying vec3 wireframeBarycentric;

#define WireframeVertex wireframeBarycentric = CUSTOM3.xyz;

vec3 WireframeScreenDistances(vec3 b)
{
    vec3 gradientLength = vec3(
        length(vec2(dFdx(b.x), dFdy(b.x))),
        length(vec2(dFdx(b.y), dFdy(b.y))),
        length(vec2(dFdx(b.z), dFdy(b.z))));
    return b * 2.0 / max(gradientLength, vec3(1e-8));
}

vec3 WireframeObjectDistances(vec3 b, vec3 worldPos)
{
    // world space gradient of a function over the triangle, from its screen space derivatives
    vec3 jx = dFdx(worldPos);
    vec3 jy = dFdy(worldPos);
    float gxx = dot(jx, jx);
    float gxy = dot(jx, jy);
    float gyy = dot(jy, jy);
    float det = max(gxx * gyy - gxy * gxy, 1e-20);
    mat2 inverseGram = mat2(vec2(gyy, -gxy), vec2(-gxy, gxx)) / det;

    vec2 c0 = inverseGram * vec2(dFdx(b.x), dFdy(b.x));
    vec2 c1 = inverseGram * vec2(dFdx(b.y), dFdy(b.y));
    vec3 g0 = c0.x * jx + c0.y * jy;
    vec3 g1 = c1.x * jx + c1.y * jy;
    vec3 g2 = -g0 - g1;

    // |g_i| = 1 / altitude_i, and the triangle area is 1 / (2 |g0 x g1|)
    float area = 1.0 / max(2.0 * length(cross(g0, g1)), 1e-20);
    vec3 edgeLength = 2.0 * area * vec3(length(g0), length(g1), length(g2)); // edge i is opposite corner i

    // angle at corner 2, g0 and g1 are the inward normals of the two edges that meet there
    float cosCorner2 = -dot(g0, g1) / max(length(g0) * length(g1), 1e-20);

    // geom_objectspace computes the angle as acos(dot(v0, v1) / length(v0)) (missing the / length(v1)), so the "area"
    // isn't really the area. replicated here so line thickness matches existing content. unity gets NaN when the acos
    // argument goes past 1 (big triangles), this clamps it instead
    float angle = acos(clamp(edgeLength.y * cosCorner2, -1.0, 1.0));
    float unityArea = 0.5 * edgeLength.x * edgeLength.y * sin(angle);

    return b * unityArea / max(edgeLength, vec3(1e-20));
}

#ifdef _SCREENSPACE
#define WireframeDistances(worldPos) WireframeScreenDistances(wireframeBarycentric)
#else
#define WireframeDistances(worldPos) WireframeObjectDistances(wireframeBarycentric, worldPos)
#endif

// unity's line_lerp: 1 on the lines, 0 elsewhere, antialiased
float WireframeLineLerp(vec3 dist)
{
    float d = min(dist.x, min(dist.y, dist.z));
    float aaf = fwidth(d);
    return 1.0 - smoothstep(_Thickness - aaf, _Thickness, d);
}

#endif
