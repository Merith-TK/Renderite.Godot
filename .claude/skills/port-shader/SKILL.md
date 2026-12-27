---
name: port-shader
description: Port a Resonite Unity shader (from Resources/Shaders_Unity/) to a Godot .gdshader in Resources/Shaders/. Use when asked to port, implement, or fix a Resonite shader, or when the renderer logs "Unimplemented: <ShaderName>".
---

Port the Resonite shader named in $ARGUMENTS (or the one the user described) to Godot.

1. Read `WRITING_SHADERS.md` in full — it defines the macros and rules below.
2. Find the source in `Resources/Shaders_Unity/` (`.shader` plus any `.cginc` includes it uses). If the dump has a `metadata.json`, the output filename comes from `sourceFile.filename` with `.gdshader` — this can differ from the folder name, and must match the name the host sends in `ShaderUpload` (see `Source/Assets/MaterialManager.cs`). Note `variantGroups`/`uniqueKeywords`: keywords arrive as `#define`s prepended at runtime, so branch on them with `#if defined(...)` and do not define them yourself.
3. Use an existing port as the template — `Resources/Shaders/Unlit.gdshader` (unlit), `PBSMetallic.gdshader` (lit), `UI_Unlit.gdshader` (rect clipping).
4. Write `Resources/Shaders/<Name>.gdshader`:
   - `shader_type spatial;` and include from `res://Resources/ShaderIncs/`: `ResoniteIncludes` always when textures are used; `ResoniteBlendMode` / `ResoniteCullMode` / `ResoniteZTestMode` / `ResoniteZWriteMode` if the Unity shader has `_SrcBlend`/`_DstBlend`, `_Cull`, `_ZTest`, `_ZWrite`.
   - Textures via `ColorTexture2D*` / `MapTexture2D*` macros (name without leading underscore, no semicolon), `STData(Name)` for `_ST` data, and `SampleTexture` / `SampleSTTexture` / `SampleSTTextureData` — never raw `texture()` on Resonite textures.
   - Keep uniform names identical to the Unity property names (including leading `_`); material updates map to them by name.
   - Rect clipping: `vec4` uniform + `DefineRectClip`, `StartRectClip` in `vertex()`, `DoRectClip(rect);` first in `fragment()`.
   - `ColorMask` is unimplemented — leave a comment.
5. Do not create the `.uid` file by hand; tell the user to open the project in the editor so Godot generates it, and to commit it alongside the shader.
6. Never copy Unity source files out of `Resources/Shaders_Unity/` into tracked paths, and never stage that folder.
7. Summarize which keywords/features were ported and anything left unimplemented, and remind the user to test in-editor.
