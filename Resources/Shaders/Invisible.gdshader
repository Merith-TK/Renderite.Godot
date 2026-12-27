shader_type spatial;
render_mode unshaded, cull_disabled, shadows_disabled;

// Port of Common/Invisible.shader
// never draws anything. like unity, every vertex is collapsed to (0, 0, 0, 0) so nothing gets rasterized,
// which also keeps it out of shadow maps

void vertex()
{
    POSITION = vec4(0.0);
}

void fragment()
{
    discard;
}
