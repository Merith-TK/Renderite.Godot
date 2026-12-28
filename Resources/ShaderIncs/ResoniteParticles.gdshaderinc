// Added by ShaderInstance in front of vertex() for particles, see ParticleShader. RENDERITE_PARTICLES is
// 1 for billboards, 2 for meshes and 3 for trails. All formulas are measured from unity's particle system.
//
// The matrix of an instance is position, rotation and size as sent by the host. Everything that depends on the camera
// happens here, so it's right for each camera that draws the same particles.
// Vectors ending in U are in unity's space (X mirrored), everything else is in godot's.

#ifndef RENDERITE_PARTICLES_INCLUDED
#define RENDERITE_PARTICLES_INCLUDED

const vec3 PARTICLE_FLIP = vec3(-1.0, 1.0, 1.0);

#if RENDERITE_PARTICLES == 3

// texture mode (TrailTextureMode), whether there's lighting data
instance uniform vec4 renderite_trail;

// Direction of a segment on the screen. In perspective, unity does that for orthogonal cameras too
vec2 TrailDirection(vec3 from, vec3 to, mat3 camera, vec3 eye, vec2 fallback)
{
    vec3 s = (to - from) * camera;
    vec3 p = (from - eye) * camera;
    vec2 direction = s.xy * p.z - p.xy * s.z;
    float size = length(direction);
    return dot(s, s) < 1e-12 || size < 1e-9 ? fallback : direction / size;
}
vec2 TrailSmooth(vec2 previous, vec2 next)
{
    vec2 sum = previous + next;
    float size = length(sum);
    return size < 1e-5 ? next : sum / size;
}
// The direction before the first point. Unity fills shorter trails up to the longest one, which makes them start sideways
vec2 TrailStart(vec2 direction, bool filled)
{
    return filled ? TrailSmooth(TrailSmooth(vec2(-1.0, 0.0), direction), direction) : direction;
}
// The side with v = 1, and the tangent. Unity smooths the directions by averaging each with the result of the one before, so what's further back than
// the known neighbors barely matters. The start is exact, with filled for the first three points of trails that aren't the longest
void TrailSide(vec3 previous2, vec3 previous, vec3 center, vec3 next, vec3 next2, bool filled, mat4 inverseView, out vec3 side, out vec3 tangent)
{
    mat3 camera = mat3(normalize(inverseView[0].xyz), normalize(inverseView[1].xyz), -normalize(inverseView[2].xyz));
    vec3 eye = inverseView[3].xyz;
    vec2 none = vec2(0.0);
    vec2 a = TrailDirection(previous2, previous, camera, eye, none);
    vec2 b = TrailDirection(previous, center, camera, eye, a);
    vec2 c = TrailDirection(center, next, camera, eye, b);
    vec2 d = TrailDirection(next, next2, camera, eye, c);
    vec2 before;
    if (a != none) before = TrailSmooth(TrailSmooth(TrailStart(a, filled), b), c);
    else if (b != none) before = TrailSmooth(TrailStart(b, filled), c);
    else before = TrailStart(c != none ? c : d, filled);
    bool last = distance(center, next) < 1e-6 && distance(next, next2) < 1e-6;
    vec2 current = last ? before : TrailSmooth(before, d);
    vec2 direction = TrailSmooth(before, current);
    side = camera * vec3(-direction.y, direction.x, 0.0);
    tangent = camera * vec3(current, 0.0);
}

#else

// inverse of the node's matrix, and its scale
instance uniform vec4 renderite_node0;
instance uniform vec4 renderite_node1;
instance uniform vec4 renderite_node2;
// alignment (BillboardAlignment or MeshAlignment), smallest and largest size on the screen
instance uniform vec4 renderite_particle;

mat3 ParticleNodeInverse()
{
    return mat3(renderite_node0.xyz, renderite_node1.xyz, renderite_node2.xyz);
}
vec3 ParticleNodeScale()
{
    return vec3(renderite_node0.w, renderite_node1.w, renderite_node2.w);
}

// Tile of a texture sheet, from the top left to the bottom right
vec2 ParticleFrame(vec2 uv, vec4 custom)
{
    if (custom.y * custom.z <= 1.0) return uv;
    float frame = min(floor(custom.x + 0.5), custom.y * custom.z - 1.0);
    vec2 tile = vec2(mod(frame, custom.y), floor((frame + 0.5) / custom.y));
    return vec2(tile.x + uv.x, custom.z - 1.0 - tile.y + uv.y) / custom.yz;
}

// Right, up and forward of what the particle faces: the camera's plane, or its position. Unity ignores the camera's roll for the second one,
// by turning the particle around its Z axis (before its own rotation)
mat3 ParticleFacing(vec3 center, mat4 inverseView, bool position, out mat3 roll)
{
    roll = mat3(1.0);
    vec3 right = normalize(inverseView[0].xyz);
    vec3 up = normalize(inverseView[1].xyz);
    vec3 forward = -normalize(inverseView[2].xyz);
    if (!position) return mat3(right, up, forward);
    vec3 level = cross(forward, vec3(0.0, 1.0, 0.0));
    if (dot(level, level) > 1e-8)
    {
        level = normalize(level);
        float c = dot(right, level);
        float s = dot(right, cross(level, forward));
        roll = mat3(vec3(c, -s, 0.0), vec3(s, c, 0.0), vec3(0.0, 0.0, 1.0));
    }
    vec3 toParticle = center - inverseView[3].xyz;
    if (dot(toParticle, toParticle) > 1e-12) forward = normalize(toParticle);
    right = normalize(cross(forward, up));
    return mat3(right, cross(right, forward), forward);
}

// Rotation and size of the instance
void ParticleShape(mat3 model, out mat3 rotationU, out vec3 size)
{
    mat3 raw = ParticleNodeInverse() * model;
    size = vec3(length(raw[0]), length(raw[1]), length(raw[2]));
    rotationU = mat3(raw[0] / size.x * PARTICLE_FLIP * -1.0, raw[1] / size.y * PARTICLE_FLIP, raw[2] / size.z * PARTICLE_FLIP);
}

#if RENDERITE_PARTICLES == 1

void ParticleBillboard(mat4 model, mat4 inverseView, mat4 projection, vec2 corner, out vec3 offset, out vec3 normal)
{
    vec3 center = model[3].xyz;
    vec3 scale = ParticleNodeScale();
    mat3 rotationU;
    vec3 size;
    ParticleShape(mat3(model), rotationU, size);
    int alignment = int(renderite_particle.x + 0.5);

    // the limits are relative to the width of the view at the particle's depth
    vec3 toParticle = center - inverseView[3].xyz;
    vec3 forward = -normalize(inverseView[2].xyz);
    bool orthogonal = projection[3][3] > 0.5;
    float viewWidth = 2.0 / projection[0][0] * (orthogonal ? 1.0 : max(dot(toParticle, forward), 0.0));
    float largest = max(size.x, size.y) * max(abs(scale.x), max(abs(scale.y), abs(scale.z)));
    float limited = max(min(largest, renderite_particle.z * viewWidth), renderite_particle.y * viewWidth);
    float limit = largest > 0.0 ? limited / largest : 1.0;

    vec3 across; // from u = 0 to u = 1
    vec3 along; // from v = 0 to v = 1
    vec3 start = vec3(0.0); // relative to the middle
    if (alignment == 4)
    {
        // stretched along its direction, with the front at the position
        mat3 roll;
        mat3 camera = ParticleFacing(center, inverseView, false, roll);
        vec3 direction = inverse(ParticleNodeInverse()) * (rotationU[2] * PARTICLE_FLIP);
        direction = dot(direction, direction) > 0.0 ? normalize(direction) : direction;
        if (scale.x < 0.0) direction = -direction;
        vec3 s = direction * camera;
        vec3 p = toParticle * camera;
        vec2 side = s.xy * p.z - p.xy * s.z;
        side = dot(side, side) > 0.0 ? normalize(side) : side;
        across = -direction * size.y * abs(scale.x);
        along = scale * (camera * vec3(side.y, -side.x, 0.0)) * size.x * limit;
        start = across * 0.5;
    }
    else
    {
        size *= limit;
        if (alignment < 2)
        {
            // unity turns billboards the other way around their Z axis than everything else, and Facing also around the others
            float a = rotationU[0].y;
            float b = rotationU[1].y;
            float n = a * a + b * b;
            vec2 turn = n > 1e-10 ? vec2(b * b - a * a, 2.0 * a * b) / n : vec2(1.0, 0.0);
            mat3 roll;
            mat3 facing = ParticleFacing(center, inverseView, alignment == 1, roll);
            mat3 turned = rotationU * mat3(vec3(turn.x, -turn.y, 0.0), vec3(turn.y, turn.x, 0.0), vec3(0.0, 0.0, 1.0)) * roll;
            vec3 x = turned[0] * size.x;
            vec3 y = turned[1] * size.y;
            if (alignment == 1)
            {
                // mirrored by (-1, -1, 1) on both sides
                x = x * vec3(1.0, 1.0, -1.0);
                y = y * vec3(1.0, 1.0, -1.0);
                across = facing * (scale * x);
                along = facing * (scale * y);
            }
            else
            {
                across = scale * (facing * x);
                along = scale * (facing * y);
            }
        }
        else
        {
            // unity gets the direction and an angle around it, and applies the node's scale in between
            vec3 z = rotationU[2];
            vec3 right = cross(vec3(0.0, 0.0, 1.0), z);
            right = dot(right, right) > 1e-10 ? normalize(right) : vec3(0.0, 1.0, 0.0);
            mat3 base = mat3(right, cross(z, right), z);
            right = normalize(scale * right);
            mat3 scaled = mat3(right, cross(normalize(scale * z), right), z);
            mat3 node = inverse(ParticleNodeInverse());
            node = mat3(node[0] / scale.x, node[1] / scale.y, node[2] / scale.z);
            across = node * (PARTICLE_FLIP * (scaled * (scale * (rotationU[0] * base) * size.x)));
            along = node * (PARTICLE_FLIP * (scaled * (scale * (rotationU[1] * base) * size.y)));
        }
    }
    offset = start + across * corner.x + along * corner.y;
    normal = cross(across, along);
    normal = dot(normal, normal) > 0.0 ? normalize(normal) : -forward;
}

#else

void ParticleMesh(mat4 model, mat4 inverseView, vec3 vertex, vec3 vertexNormal, vec3 vertexTangent, out vec3 offset, out vec3 normal, out vec3 tangent)
{
    mat3 linear = mat3(model);
    int alignment = int(renderite_particle.x + 0.5);
    if (alignment >= 2)
    {
        offset = linear * vertex;
        normal = normalize(vertexNormal * inverse(linear));
        tangent = normalize(vertexTangent * inverse(linear)); // the same as the normal in unity
        return;
    }
    mat3 rotationU;
    vec3 size;
    ParticleShape(linear, rotationU, size);
    vec3 scale = ParticleNodeScale();
    mat3 roll;
    mat3 facing = ParticleFacing(model[3].xyz, inverseView, alignment == 1, roll);
    rotationU = rotationU * roll;
    offset = facing * (scale * (rotationU * (size * vertex * PARTICLE_FLIP)));
    normal = normalize(facing * (rotationU * (vertexNormal * PARTICLE_FLIP / size) / scale));
    tangent = normalize(facing * (rotationU * (vertexTangent * PARTICLE_FLIP / size) / scale));
}

#endif
#endif
#endif
