// The start of vertex() for particles, see ResoniteParticles.gdshaderinc. Turns the vertex into the one that unity's particle
// system would give the shader. In its own block, because the rest of vertex() can use the same names
{
    // of the instance, which includes the particle's own matrix
    mat3 particleInverse = inverse(mat3(MODEL_MATRIX));
    mat3 particleNormals = inverse(MODEL_NORMAL_MATRIX);
    vec3 particleOffset;
    vec3 particleNormal;
    vec3 particleTangent = vec3(-1.0, 0.0, 0.0);
    float particleSign = -1.0;
#if RENDERITE_PARTICLES == 3
    bool trailFilled = UV.y > 1.5;
    if (trailFilled) UV.y -= 2.0;
    vec3 trailSide;
    vec3 trailTangent;
    TrailSide((MODEL_MATRIX * vec4(CUSTOM0.xyz, 1.0)).xyz, (MODEL_MATRIX * vec4(CUSTOM1.xyz, 1.0)).xyz, (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz,
        (MODEL_MATRIX * vec4(CUSTOM2.xyz, 1.0)).xyz, (MODEL_MATRIX * vec4(CUSTOM3.xyz, 1.0)).xyz, trailFilled, INV_VIEW_MATRIX, trailSide, trailTangent);
    particleOffset = trailSide * CUSTOM0.w * pow(abs(determinant(mat3(MODEL_MATRIX))), 1.0 / 3.0) * (UV.y - 0.5);
    particleNormal = vec3(0.0, 0.0, 1.0);
    if (renderite_trail.y > 0.5)
    {
        particleNormal = normalize(INV_VIEW_MATRIX[2].xyz);
        particleTangent = trailTangent;
    }
    // CUSTOM1.w and CUSTOM2.w are the length up to here and of the trail, CUSTOM3.w and UV.x the same in points
    int trailMode = int(renderite_trail.x + 0.5);
    if (trailMode == 0) UV.x = CUSTOM2.w > 0.0 ? CUSTOM1.w / CUSTOM2.w : 0.0;
    else if (trailMode == 1) UV.x = CUSTOM1.w * (length(MODEL_MATRIX[0].xyz) + length(MODEL_MATRIX[1].xyz) + length(MODEL_MATRIX[2].xyz)) / 3.0;
    else if (trailMode == 2) UV.x = CUSTOM3.w / max(UV.x, 1.0);
    else UV.x = CUSTOM3.w;
    VERTEX += particleInverse * particleOffset;
#else
#if RENDERITE_PARTICLES == 1
    ParticleBillboard(MODEL_MATRIX, INV_VIEW_MATRIX, PROJECTION_MATRIX, UV - 0.5, particleOffset, particleNormal);
#else
    particleSign = dot(cross(NORMAL, TANGENT), BINORMAL) < 0.0 ? -1.0 : 1.0;
    ParticleMesh(MODEL_MATRIX, INV_VIEW_MATRIX, VERTEX, NORMAL, TANGENT, particleOffset, particleNormal, particleTangent);
#endif
    UV = ParticleFrame(UV, INSTANCE_CUSTOM);
    VERTEX = particleInverse * particleOffset;
#endif
    NORMAL = normalize(particleNormals * particleNormal);
    // godot transforms these with the regular matrix. it also normalizes both, unity doesn't normalize the binormal
    TANGENT = normalize(particleInverse * particleTangent);
    BINORMAL = normalize(particleInverse * (cross(particleNormal, particleTangent) * particleSign));
}
#if RENDERITE_PARTICLES != 2
    // not what these are used for in other meshes
    UV2 = vec2(0.0);
#endif
