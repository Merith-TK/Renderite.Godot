// Emulates unity's Stencil { Ref[_Stencil] Comp[_StencilComp] Pass[_StencilOp] } and ColorMask[_ColorMask] blocks.
// The material properties are converted to godot's stencil_mode on the C# side (MaterialInstance.UpdateStencil),
// which defines STENCIL_MODE_ARGS for the shader variant. See that function for the limitations.
//
// Include this in any shader whose unity source has a Stencil block, and call ApplyColorMask at the end of fragment().

#ifdef STENCIL_MODE_ARGS
stencil_mode STENCIL_MODE_ARGS;
#endif

// godot has no color write mask. ColorMask 0 is only really used for invisible stencil writers,
// so emulate it by making the fragment fully transparent (it still writes stencil)
#ifdef COLOR_MASK_NONE
#define ApplyColorMask ALPHA = 0.0;
#else

// godot only wants transparent materials to read stencil: opaque ones also draw to the depth prepass, which has no stencil, so
// they would hide what's behind them even where the stencil test fails.
// nested, because godot doesn't compile an #if with an undefined macro and not every shader defines BLEND_MODE
#ifdef STENCIL_READ
#ifdef BLEND_MODE
#if BLEND_MODE == 0
#define STENCIL_READ_OPAQUE
#endif
#endif
#endif

#ifdef STENCIL_READ_OPAQUE
#define ApplyColorMask ALPHA = 1.0;
#else
#define ApplyColorMask
#endif

#endif
