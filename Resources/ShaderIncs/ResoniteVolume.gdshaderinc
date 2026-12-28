// Shared parts of unity's Volume/*.shader (VolumeUnlit, FogBoxVolume): ray marching through the mesh's unit cube.
// Unity renders the back faces (Cull Front) without depth testing and finds where the view ray enters the cube.
// The cube math works in unity object space (UnitySpace, godot's mesh space is mirrored on x).
//
// Usage: VolumeVertex in vertex(), then volumeOrigin / volumeCamera (unity object space) in fragment()
#ifndef RESONITE_VOLUME
#define RESONITE_VOLUME
// for ResoniteSplatMark.gdshaderinc
#define ALWAYS_TRANSPARENT

render_mode unshaded, cull_front, depth_test_disabled, depth_draw_never, shadows_disabled;

uniform sampler2D _VolumeSceneDepth : hint_depth_texture, filter_nearest;

// the back face position and the camera position, in unity object space
varying vec3 volumeOrigin;
varying vec3 volumeCamera;

// where the eye is. in VR CAMERA_POSITION_WORLD is between the eyes, then the inside would look flat
#define VolumeEyePosition (INV_VIEW_MATRIX * vec4(EYE_OFFSET, 1.0)).xyz

#define VolumeVertex volumeOrigin = UnitySpace(VERTEX); volumeCamera = UnitySpace((inverse(MODEL_MATRIX) * vec4(VolumeEyePosition, 1.0)).xyz);

// unity space object position to godot view space
#define VolumeObjectToView(p) (VIEW_MATRIX * MODEL_MATRIX * vec4(UnitySpace(p), 1.0)).xyz

vec3 LinePlaneIntersection(vec3 linePoint, vec3 lineDirection, vec3 planePoint, vec3 planeNormal)
{
    vec3 diff = linePoint - planePoint;
    float prod1 = dot(diff, planeNormal);
    float prod2 = dot(lineDirection, planeNormal);
    float prod3 = prod1 / prod2;
    return linePoint - lineDirection * prod3;
}

void FilterPoint(vec3 refPoint, vec3 newPoint, vec2 checkSquare, inout vec3 lastPoint, inout float lastDistance)
{
    if (any(greaterThan(abs(checkSquare), vec2(0.5)))) return;

    float dist = distance(refPoint, newPoint);
    if (dist < lastDistance)
    {
        lastDistance = dist;
        lastPoint = newPoint;
    }
}

// the closest point where the line crosses the unit cube's surface (or the line point if it doesn't)
vec3 IntersectUnitCube(vec3 linePoint, vec3 lineDirection)
{
    vec3 i0 = LinePlaneIntersection(linePoint, lineDirection, vec3(-0.5, 0.0, 0.0), vec3(-1.0, 0.0, 0.0));
    vec3 i1 = LinePlaneIntersection(linePoint, lineDirection, vec3(0.5, 0.0, 0.0), vec3(1.0, 0.0, 0.0));
    vec3 i2 = LinePlaneIntersection(linePoint, lineDirection, vec3(0.0, -0.5, 0.0), vec3(0.0, -1.0, 0.0));
    vec3 i3 = LinePlaneIntersection(linePoint, lineDirection, vec3(0.0, 0.5, 0.0), vec3(0.0, 1.0, 0.0));
    vec3 i4 = LinePlaneIntersection(linePoint, lineDirection, vec3(0.0, 0.0, -0.5), vec3(0.0, 0.0, -1.0));
    vec3 i5 = LinePlaneIntersection(linePoint, lineDirection, vec3(0.0, 0.0, 0.5), vec3(0.0, 0.0, 1.0));

    float dist = 65000.0;
    vec3 p = linePoint;

    FilterPoint(linePoint, i0, i0.yz, p, dist);
    FilterPoint(linePoint, i1, i1.yz, p, dist);
    FilterPoint(linePoint, i2, i2.xz, p, dist);
    FilterPoint(linePoint, i3, i3.xz, p, dist);
    FilterPoint(linePoint, i4, i4.xy, p, dist);
    FilterPoint(linePoint, i5, i5.xy, p, dist);

    return p;
}

vec3 clamp_inside_unit_cube(vec3 pos, vec3 dir)
{
    if (all(lessThanEqual(abs(pos), vec3(0.5)))) return pos;
    return IntersectUnitCube(pos, dir);
}

#endif
