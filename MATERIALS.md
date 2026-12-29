# Materials: why everything was white, and what resolite taught us

AI disclosure: written by Lantern (a Muse Spark agent) at Zach's
direction, 2026-12-28, on branch `muse/no-mod-shader-identity`.
Companion to [SHADER_IDENTITY.md](SHADER_IDENTITY.md): that file is
about recovering *which* shader a material uses without the
patches mod; this one is about why, once identified, materials
still rendered washed white/grey with textures mostly missing,
and what was ported from resolite (Zach's direction: "see what
work we can take from resolite and port it on over since we KNOW
that resolite can handle MOST shit").

## What the host sends (evidence from the code)

- `MaterialPropertyIdRequest`: the host asks the renderer to
  assign integer ids to property names (`_Color`, `_MainTex`,
  `_Metallic`, ...). `MaterialManager.PropertyIdMap` is that
  table; the first six entries are pre-seeded blend/cull/ztest
  names the renderer intercepts.
- `MaterialsUpdateBatch`: per material, `SetShader`, then
  `SetFloat` / `SetFloat4` / `SetFloat4x4` / arrays / `SetTexture`
  updates by property id. `MaterialInstance.SetValue` forwards
  values to `RenderingServer.MaterialSetParam` under the Unity
  name; `SetTexture` binds `<name>_Nearest/_Linear/_Anisotropic`
  plus `<name>_Flags`, which is the convention the
  `ResoniteTextureHelpers.gdshaderinc` macros declare.
- Texture uploads arrive separately (`SetTexture2DFormat`,
  `SetTexture2DProperties`, `SetTexture2DData`) and replace the
  placeholder RID in place, so a texture bound before its data
  arrives still shows up.
- Render type, source/destination blend, cull, ztest and zwrite
  arrive as ordinary float properties and become shader variant
  defines (`BLEND_MODE`, `CULL_MODE`, `ZTEST_MODE`, `ZWRITE_MODE`)
  prepended to the shader source.

So names and values were arriving and being bound under the names
the ported shaders declare. The drop was elsewhere.

## Root causes found

### 1. Feature keywords gate the actual sampling (the white)

The hand-ported shaders were written for the patches mod, which
supplied Unity keywords in `ShaderUpload.file`. The ports gate
real work behind those keywords:

- `Unlit.gdshader:33,62` — texture sampled only under `_TEXTURE`,
  `_Color` applied only under `_COLOR`. With neither define the
  fragment is `vec4(1.0)`: flat white, whatever the host set.
  Unlit was 19 of the 90 uploads in Zach's home.
- `PBSMetallic.gdshader` / `PBSDualSided.gdshader` — albedo
  samples unconditionally (why some things rendered correctly),
  but normal map (`_NORMALMAP`), metallic-gloss map
  (`_METALLICGLOSSMAP`), emission (`_EMISSION`), parallax
  (`_PARALLAXMAP`) and detail (`_DETAIL_MULX2`) are all gated.
- `TextUnlit.gdshader:26` / `UI_TextUnlit.gdshader` — without
  `MSDF`/`SDF`/`RASTER` the atlas is never decoded; TextUnlit
  writes no ALBEDO at all.
- `UI_Unlit.gdshader` samples unconditionally (why UI panels and
  the blue panel rendered right); only mask/alpha-clip gated.

Unpatched, no keywords arrive (`keywords=[]` in every log line),
so every gated path was off. Identity was solved; features were
not.

### 2. Property id 6 collision ate one float property

`PropertyIdMap` pre-seeded six names (ids 0–5) with `_ZWrite`
commented out ("TODO: this breaks text right now"), but
`ZWriteProperty` is the constant 6. The first unknown property
name the host requested was therefore assigned id 6, and the
`SetFloat` switch intercepted it as a ZWrite update: its value
never reached the material, and it set a spurious depth-write
variant instead. Which property died depended on request order.

The "breaks text" note was probably root cause 3:

### 3. `_ZWrite` mapping was inverted

Unity `_ZWrite` 1 = write depth, 0 = do not. The switch mapped
1 → `ZWriteOff`, 0 → `ZWriteOn`. Transparent materials wrote
depth and opaque ones did not.

### 4. PBSMetallic ignored cull/ztest/zwrite variants

`PBSMetallic.gdshader` included only the blend-mode include, so
`CULL_MODE`/`ZTEST_MODE`/`ZWRITE_MODE` defines did nothing on the
most common shader in the scene. The Matcap/Reflection/Refract
approximations had the same gap for cull/zwrite.

### 5. Metallic default 1.0

`PBSMetallic`/`PBSDualSided` declared `_Metallic = 1.0`. Any
surface whose `_Metallic` scalar had not landed (see cause 2)
rendered as grey metal. Resolite's translation defaults metallic
to 0 when no map/scalar says otherwise.

### 6. Disabled objects visible: visibility applied only on signal

`SceneInstance` called `InstanceSetVisible` only from the
transform's visibility-changed signal, and only if the instance
already had a mesh (`InstanceValid`). An object disabled before
its mesh arrived, or created under an already-hidden subtree,
never got the signal replayed and rendered anyway — the jutting
geometry in Zach's screenshot is that shape. There is no
per-renderer enabled flag in the mesh-state updates this code
reads; visibility rides the transform tree, so this was the
renderer-side bug to fix.

### 7. Smaller drops

- `MaterialInstance.Shader` setter cleared the texture cache, so
  flag updates stopped and textures the host did not resend after
  `SetShader` were forgotten; it also reset blend mode to opaque
  until resent. Params themselves survive
  `material_set_shader` in Godot 4.7.2 (verified in a scratch
  project), so this was a cache bug, not a Godot one.
- `ImageHelpers.Create` swizzle cases (ARGB32/BGRA32/ARGBHalf)
  passed the `-1` "unsupported" format to `CreateFromData`
  instead of the format they swizzle into.
- `UnlitDistanceLerp.gdshader` alpha-test branch referenced a
  bare `Cutoff` that does not exist; it would not compile with
  `ALPHA_TEST` defined.

## What was ported from resolite

Resolite translates material *records* to `StandardMaterial3D`
and decides features from which fields are present. The mechanism
does not transfer (this renderer has hand-ported shaders, not
StandardMaterial3D), but the knowledge does:

- **Presence means feature.** A non-null `_BumpMap` texture in
  the property stream means normal mapping, exactly as a normal
  texture in a resolite record does. New
  `Source/Assets/MaterialKeywordInference.cs` is the mapping
  table: property presence + render type + original shader name
  → feature defines. `MaterialInstance` tracks presence, and
  when the inferred set changes it rebinds the material to a
  shader variant carrying those defines and reapplies every
  cached parameter.
- **Emission only from the map.** Resolite learned that
  `EmissiveColor` is often white while the emissive map is
  black, and color-only emission washes surfaces flat white.
  Inference therefore enables `_EMISSION` only when an
  `_EmissionMap` texture is present, never from
  `_EmissionColor` alone. (The shader already multiplies
  color × map, which is the other half of that lesson.)
- **Metallic/roughness defaults.** Metallic defaults to 0;
  roughness is `1 - _Glossiness` as before. When a
  metallic-gloss map is present the shader multiplies map ×
  scalars (Unity semantics); resolite instead zeroes the
  scalars because its record scalars already include the map.
  The host stream follows Unity, so the shader form stays.
- **Cutout from render type.** Resolite maps its blend field to
  alpha-scissor with the record's cutoff. Here render type
  `TransparentCutout` already drives `BLEND_MODE 1`; inference
  additionally enables `_ALPHATEST`/`ALPHACLIP`/`ALPHA_TEST` and
  mask-clip (vs mask-multiply) from the same signal.
- **Vertex-color albedo.** `PBS_VertexColorMetallic` family
  approximations now multiply albedo by `COLOR` under
  `_VERTEXCOLORS`, inferred from the original shader name
  (nothing in the property stream carries it). The resolver now
  keeps `OriginalName` through family approximation for this.
- **Text is MSDF.** Resolite has no text path; this is the
  Resonite atlas fact the mod's keywords used to confirm.
  `MSDF` is inferred always for the text shaders, `OUTLINE`
  when outline size/color says so.

Not ported, deliberately: resolite's ORM repack (the host sends
Unity metallic-gloss layout and the shader already reads it),
its toon-as-PBR approximation (already the family rule here),
and its sky handling (`Projection360` approximation already
exists). Whether PBS/Unlit would render better as
`StandardMaterial3D` translation than as shader ports is a real
question — resolite proves the translation quality — but ripping
out the shader library is Zach's call, not this change's. The
inference layer is what the ports were missing; with it, they
should be judged on a fresh screenshot first.

## Fixes in this change

- `MaterialKeywordInference.cs` (new) + `MaterialInstance`
  presence tracking, param cache, rebind-on-define-change;
  `ShaderInstance` variants keyed by bitfield + defines, with
  host keywords de-duplicated.
- `_ZWrite` restored at property id 6; mapping un-inverted.
- Cull/ztest/zwrite includes added to PBSMetallic; cull/zwrite
  to Matcap/Reflection/Refract.
- `_Metallic` default 0.0 in both PBS shaders; vertex-color
  albedo branch added.
- Visibility applied at instance creation and when a mesh
  arrives, not only on signal.
- Texture cache and blend state survive shader changes.
- ImageHelpers swizzle formats; UnlitDistanceLerp `Cutoff` typo.

## Verification

- Standalone harness: 44 checks, 0 failures (was 32; 12 new
  inference/original-name checks). Run:
  `dotnet run --project Tests/ShaderIdentityResolverCheck`.
- Shader compile check: scratch Godot 4.7.2 Compatibility
  project, 16 cases (every touched shader with the define
  combinations inference + variants can prepend), no shader
  errors; screenshot shows Unlit textured/green instead of
  white. Forward+ not testable on the VM (software Vulkan).
- `MaterialInstance`/`ShaderInstance`/`MaterialKeywordInference`
  type-checked against stub Godot types (full project needs a
  Resonite install to build; that remains Zach-verified).
- Rust parser unchanged; no bundle or game data committed.

## Remaining gaps, ranked

1. **Material property blocks are discarded.**
   `MaterialManager` reads and throws away property-block
   updates (the `isMaterialPropertyBlock` branch is a TODO).
   Per-renderer overrides — alpha, tint — live there, so some
   objects will still show wrong until blocks are applied as
   per-instance material overrides. This may also explain part
   of the "disabled" geometry if it was hidden by alpha.
2. **Keyword variants presence cannot distinguish.** Mask
   multiply vs clip (guessed from render type), overlay depth
   behavior, polar UV, right-eye ST, detail scaling, specular
   setup. The variant index in the bundle is still undecodable
   without the host keyword list (SHADER_IDENTITY.md).
3. **Texture mipmaps ignored.** `TextureManager` records
   `mipmapCount` but always creates base-level-only images;
   anisotropic/mipmap filtering then has nothing to sample.
   Host data smaller than base level becomes an empty DXT1.
4. **Toon is still PBS.** `xstoon2.0` (3 bundles in the
   inventory) approximated by PBSMetallic; a toon ramp port is
   the honest fix, ranked in SHADER_IDENTITY.md.
5. **Sorting order / render queue ignored** (`SetRenderQueue`
   is a no-op), so transparent ordering is Godot's guess.
6. **Cubemaps, 3D and render textures unhandled** in
   AssetManager; reflection approximation uses Godot's
   environment instead of the host cubemap.
