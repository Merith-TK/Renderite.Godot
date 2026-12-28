// Emulates unity's two pass "overlay" shaders (OverlayUnlit, OverlayFresnel): one pass with ZTest Greater using the
// "behind" inputs, and one with ZTest LEqual using the "front" inputs. Here it's a single pass with depth testing
// disabled, which picks the inputs per pixel by comparing against the scene depth.
// Reading the depth texture also puts these materials in godot's transparent pass.
#ifndef RESONITE_OVERLAY
#define RESONITE_OVERLAY
// for ResoniteSplatMark.gdshaderinc
#define ALWAYS_TRANSPARENT

render_mode depth_test_disabled;

uniform sampler2D _OverlaySceneDepth : hint_depth_texture, filter_nearest;

// ZWRITE_MODE comes from ResoniteZWriteMode.gdshaderinc, which has to be included before this

#if ZWRITE_MODE == 0
// unity's first pass also writes depth where something else is in front, so the front pass always draws over it
#define OverlayIsBehind false
#else
// small bias so surfaces that are in the depth buffer themselves don't count as behind
#define OverlayIsBehind (FragmentDepth > SceneLinearDepth(_OverlaySceneDepth) + 0.0005)
#endif

#endif
