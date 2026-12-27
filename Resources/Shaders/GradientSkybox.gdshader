shader_type sky;
// Port of Skybox/GradientSkybox.shader: a base color with up to 16 directional gradients blended on top.
// This is a sky shader, RendererManager puts the active render space's skybox material on the WorldEnvironment's sky.
// NOTE: the gradient arrays come from SetFloat4Array, which relies on godot accepting a Vector4[] for a vec4 array uniform

uniform vec4 _BaseColor : source_color = vec4(1.0);
// unity declares this as an int, but it's set as a float
uniform float _Gradients = 0.0;

uniform vec4 _DirsSpread[16]; // xyz - dir, w - spread
uniform vec4 _Color0[16] : source_color;
uniform vec4 _Color1[16] : source_color;
uniform vec4 _Params[16]; // x - blendmode, y - exp, z - from, w - to

void sky()
{
    vec3 col = _BaseColor.rgb;
    // unity space direction (godot's world is mirrored on x)
    vec3 ray = normalize(EYEDIR * vec3(-1.0, 1.0, 1.0));

    int count = min(int(_Gradients), 16);
    for (int i = 0; i < count; i++)
    {
        float r = 0.5 - dot(ray, _DirsSpread[i].xyz) * 0.5;

        float spread = _DirsSpread[i].w;
        float from = _Params[i].z;
        float to = _Params[i].w;

        // rescale ratio to the target spread
        r /= spread;

        if (r > 1.0) continue;

        r = pow(r, _Params[i].y);

        // rescale to subrange
        r -= from;
        r /= (to - from);
        r = clamp(r, 0.0, 1.0);

        vec4 c = mix(_Color0[i], _Color1[i], r);

        if (_Params[i].x == 0.0) col = col * (1.0 - c.a) + c.rgb * c.a; // alpha
        else col = col + c.rgb * c.a; // additive
    }

    COLOR = col;
}
