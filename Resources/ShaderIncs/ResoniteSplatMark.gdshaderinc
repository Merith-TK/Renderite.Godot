// Marks where this material is visible, so gaussian splats aren't drawn there (SplatMarks.cs, which adds this to the end of shaders).
// Only what godot draws as opaque may do that: anything transparent comes after the splats, when nobody removes the marks anymore.
// Shaders that are always transparent have to be recognized by ShaderInstance.CanMarkSplats, or define ALWAYS_TRANSPARENT.

#ifdef BLEND_MODE
#if BLEND_MODE > 1
#define SPLAT_MARK_BLENDS
#endif
#endif

#ifdef ZWRITE_MODE
#if ZWRITE_MODE == 1
#define SPLAT_MARK_NO_DEPTH
#endif
#endif

// the last three are from ResonitePBS and ResoniteXSToon
#if !defined(ALWAYS_TRANSPARENT) && !defined(SPLAT_MARK_BLENDS) && !defined(SPLAT_MARK_NO_DEPTH) && !defined(PBS_TRANSPARENT) && !defined(XS_BLEND) && !defined(AlphaToMask)
stencil_mode write, compare_always, SPLAT_MARK;
#endif
