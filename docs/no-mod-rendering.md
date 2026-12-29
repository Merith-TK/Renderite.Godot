# Rendering without the patches mod

Written by Lantern (AI) at Zach's direction on branch
`muse/no-mod-shader-identity`. This is the record of how the
renderer recovers shader identity, material features, property
blocks, render spaces, and the skybox from what stock Resonite
already sends, with no ResoniteModLoader mod installed. Verified
rendering on Windows, Godot 4.7.2 .NET, no patches mod. No Resonite
game data is committed anywhere in this work; bundle names,
variants, and hashes below are the record.

## The finding

Renderite.Godot required a ResoniteModLoader mod "to fix shaders".
The whole mod is one Harmony transpiler on `Shader.LoadTargetVariant`
that replaces the value stored into `ShaderUpload.file` with
`<ShaderName> <keyword> <keyword> ...`, for example
`PBSMetallic _NORMALMAP _EMISSION`. The name comes from the shader
metadata source file name; the keywords decode the variant index
against the metadata keyword list. The mod is not fixing shader
code. It smuggles shader identity plus enabled variant keywords
through a field that otherwise holds something else.

Unpatched, `ShaderUpload.file` is a filesystem path to a Unity
AssetBundle containing the compiled target variant, in Resonite's
cache. That is what the Unity renderer this protocol was built for
loads, so the host sends it a path, not a name. Identity is not in
the string; it is inside the file the string points at. A real
no-mod run confirmed it: roughly ninety uploads, every `file` a
cache path, and the scene rendered with every shader on the magenta
fallback until the bundle parser existed, because bundle contents
are compressed and identity strings are not in the clear.

## Wire format and identity recovery

The bundle is UnityFS version 7 (Unity 2019.4.19f1 in the sample
parsed): header padded to a 16-byte boundary, blocks info combined
with directory info, blocks-info compression LZ4HC, data blocks
LZMA in the sample. Unity LZMA blocks carry a 5-byte props+dict
header and no uncompressed-size field; the size comes from the
block table. The parser also handles uncompressed, LZ4, and LZ4HC
blocks and blocks-info-at-end. After decompression the container
entry (`.../<name>.shader`) is a plain string, and name, container,
and variant suffix (for example `_00000040`) recover exactly.

`native/shader-identity/` is that parser: a Rust library, a CLI for
receipts, and a C ABI cdylib the C# renderer calls via P/Invoke
(`Source/Assets/NativeShaderIdentity.cs`), because the renderer is
already a Godot .NET project and needs no GDExtension coupling.
The FFI contract is one function,
`renderite_shader_identity_resolve(path, out, out_len)`, writing a
NUL-terminated tab-separated line:
`name \t container \t variant \t kw1,kw2 \t unity_version \t detail`,
returning bytes written, bytes needed when the buffer is null or
too small, or -1 on any failure. Failure is normal and never
panics across the boundary. The keywords field is keywords
*present* in the serialized Shader, not enabled; the C# side
ignores it and it is never applied as defines.

`ShaderIdentityResolver.Resolve` accepts three shapes, in order:

1. Mod format (`Name KW...`) or a bare exact library name, keywords
   applied. The mod becomes optional, not required.
2. A path whose file name carries an exact library stem.
3. A bundle path, resolved by the Rust parser and matched against
   the library, approximated by family, or fallen back.

The library is enumerated at startup from
`Resources/Shaders/*.gdshader`; there is no hardcoded list to keep
in sync. Exact shaders are everything enumerated except the
approximation stand-ins (`Fresnel`, `Wireframe`, `Matcap`,
`Projection360`, `ProceduralSkybox`, `Reflection`, `Refract`) and
the non-library `Fallback`/`ResoniteSky`. Anything unrecoverable
or unknown gets `Fallback.gdshader`, a loud magenta checker, and
the log always says so, naming the shader when known. A missing
native library is also logged loudly once, with the build command.
Per-upload detail lines are debug-only (see Logging).

Enabled keywords do not recover from the bundle alone. The
serialized Shader lists keywords it uses, not which variant
keywords are enabled, and the variant suffix is an index into the
host-side metadata keyword list; without that list it cannot be
decoded. Material features are recovered another way, below.

## Bundle inventory

Ninety real shader cache bundles from one home session, parsed by
the Rust CLI with zero errors: 33 distinct shader names. Result:
52 bundles exact library matches, 38 approximations, 0 fallback
for this inventory. Other worlds will contain other shaders, and
unknown names still land on the magenta fallback. Every bundle for
a given shader shares one container hash segment and one
`assets/staging/<n>/` index; the hash is the shader source hash
lowercased, stable per shader across variants. Variant suffixes
were distinct per bundle: 90 bundles, 90 (shader, variant) pairs.
Keyword strings present were only ever instancing/stereo plumbing,
regardless of variant value, so they do not encode the variant.

| Shader (bundle name) | Bundles | Resolution | Variants | Container hash segment |
|---|---:|---|---:|---|
| unlit | 19 | exact Unlit | 19 | `slj-d-1qomas-okbwdfvlhqrzh8` (staging/53) |
| pbsmetallic | 18 | exact PBSMetallic | 18 | `l7mjj-tb5w3jxrflbdyay7aolxy` (staging/28) |
| ui_unlit | 7 | exact UI_Unlit | 7 | `_oihxca9di3c5izmq4llkjtsvao` (staging/82) |
| projection360 | 4 | approx Projection360 | 4 | `aidlwhwjxd0ztqjqjpt7daaldcq` (staging/50) |
| ui_textunlit | 4 | exact UI_TextUnlit | 4 | `ny0m2vmykp6aixf-ldvhzd_llk8` (staging/81) |
| fresnel | 3 | approx Fresnel | 3 | `5nt82zfuruvi6zvzg1iluq29wuc` (staging/2) |
| overlayunlit | 3 | approx Unlit | 3 | `jvgxtt9uz2u5poqcnnzsvjiqisy` (staging/7) |
| xstoon2.0 | 3 | approx PBSMetallic | 3 | `8qlwjeyxctb8ar9prrtesvy-cr8` (staging/0) |
| pbsintersect | 2 | approx PBSMetallic | 2 | `nxcoyhc2mleewzoobhr8zr4vyhq` (staging/24) |
| pbsspecular | 2 | approx PBSMetallic | 2 | `kgnuo2cv-cwm0nji2rakleogjgy` (staging/41) |
| pbstriplanar | 2 | approx PBSMetallic | 2 | `1j8dcz7vcnayszsweb0bpulvpgq` (staging/44) |
| textunlit | 2 | exact TextUnlit | 2 | `vcbqiynfuzs2c3la15armhdavqy` (staging/79) |
| blur_perobject | 1 | approx Blur | 1 | `knb82lp7ripptfitvyc1ucqx8hy` (staging/59) |
| legacycirclesegment | 1 | approx UI_Unlit | 1 | `ggnvs06qdpy8qoghtc1s03mgt88` (staging/76) |
| matcap | 1 | approx Matcap | 1 | `est8iopqahejjbhgmxcdm1bff5s` (staging/4) |
| overlayfresnel | 1 | approx Fresnel | 1 | `xb6xnx3i-airt7nrcoh23butn7s` (staging/6) |
| pbscolorsplat | 1 | approx PBSMetallic | 1 | `z6mvtfphdcgwbsjvj1q3shygsh8` (staging/10) |
| pbsdualsidedtransparent | 1 | approx PBSMetallic | 1 | `t998niqbwnlycodttuzyzqy4tng` (staging/22) |
| pbsintersectspecular | 1 | approx PBSMetallic | 1 | `ens5g9zaqrxs_yf6bzqqy6wwayk` (staging/25) |
| pbslerp | 1 | approx PBSMetallic | 1 | `98trqimffon9eyrwxlgh5_g3hku` (staging/26) |
| pbslerpspecular | 1 | approx PBSMetallic | 1 | `68j57mlkzurol72nsyryc2jxgcs` (staging/27) |
| pbsrim | 1 | approx PBSMetallic | 1 | `swgtu8uje0afivkqt-z2ok6awfu` (staging/31) |
| pbsrimtransparent | 1 | approx PBSMetallic | 1 | `dqw_ldqmlzdnkwi-xjpcmaxwhcm` (staging/33) |
| pbsrimtransparentzwrite | 1 | approx PBSMetallic | 1 | `5bf1afm-cw13jltsn5ped88cycg` (staging/35) |
| proceduralskybox | 1 | approx ProceduralSkybox | 1 | `lmgpvtw5e0cxcrixjzvl9gw2m1u` (staging/75) |
| reflection | 1 | approx Reflection | 1 | `oxbuueq6rmsu7iisqt_2uyer3ai` (staging/51) |
| refract | 1 | approx Refract | 1 | `f9xjuopx-lx72futzxvkipc3spo` (staging/0) |
| ui_circlesegment | 1 | approx UI_Unlit | 1 | `0ix8i7ewboanewmdpxc0idd5zku` (staging/80) |
| unlitdistancelerp | 1 | exact UnlitDistanceLerp | 1 | `dp9olfdntuitcsaq2fbzapuq7q8` (staging/78) |
| uvrect | 1 | exact UVRect | 1 | `tqn6i8lirokff_1eq2-rflmzkmi` (staging/57) |
| wireframe | 1 | approx Wireframe | 1 | `kuricpk6tlwokdx5m5guywnwhde` (staging/54) |
| wireframedoublesided | 1 | approx Wireframe | 1 | `nzwpir5hdsmgu9d8c27ghbvsunu` (staging/55) |
| xstoon2.0_outlined | 1 | approx PBSMetallic | 1 | `estoq7-ecdy7mtz_hjdc4owao1u` (staging/1) |

## Approximations and probation

Explicit approximations are stand-in shaders in
`Resources/Shaders/`, each headed APPROXIMATION with its guesses
stated, and resolution through them logs as approximation, never
exact. `Fresnel` (rim glow), `Projection360` (equirect panorama by
view direction, single `_MainTex` sampler; the material property
name is unverified), and `ProceduralSkybox` (gradient, guessed
property names) are the settled ones, plus two remaps to existing
cousins: `blur_perobject` to `Blur`, `legacycirclesegment` to
`UI_Unlit`. Family rules cover the rest: `pbs*` and toon to
`PBSMetallic`, `ui*text*` to `UI_TextUnlit`, `ui*` to `UI_Unlit`,
`*text*` to `TextUnlit`, `*unlit*` to `Unlit`.

Probation approximations are experimental and labelled as such in
the resolver table and shader headers, because their property
names or semantics are unverified: `Matcap` (view-normal sample,
single `_MainTex` sampler chosen; may need `_Tex`), `Reflection`
(Godot environment reflection, not the host cubemap), `Refract`
(screen offset at fixed strength), and `Wireframe` for both
wireframe variants (Godot wireframe render mode, double-sided;
Compatibility also needs debug wireframe generation or it draws
solid). They exist so the scene stays readable, not as ports.

Still only approximated, ranked by inventory frequency for real
porting work: xstoon2.0 (3, a toon ramp is the honest port),
overlayunlit (3, overlay depth behavior lost), pbsintersect /
pbsspecular / pbstriplanar (2 each, their distinguishing terms
lost), then the single-bundle PBS variants and ui_circlesegment
(circle mask lost).

## Material features from property presence

Identity alone left materials washed white. The hand-ported
shaders gate real work behind Unity keywords the mod used to
supply: Unlit samples its texture only under `_TEXTURE` and
applies `_Color` only under `_COLOR`, so without defines it
renders flat white whatever the host set; PBS maps, text atlas
decoding, and UI mask/clip paths are gated the same way.

The fix ports resolite's rule: presence means feature. Resolite
translates material records and decides features from which fields
are present; the same signal exists in the property stream here.
`MaterialPresence` tracks which textures and values the host has
set on a material, and `MaterialKeywordInference` maps presence
plus render type plus identity hints to feature defines. When the
inferred set changes, the material rebinds to a shader variant
carrying those defines and reapplies every cached parameter.

| Shader | Presence signal | Define |
|---|---|---|
| Unlit | `_Tex` texture / `_Color` value | `_TEXTURE` / `_COLOR` |
| Unlit | `_OffsetTex` | `_OFFSET_TEXTURE` |
| Unlit, UI_Unlit | `_MaskTex` | mask clip if cutout, else mask multiply |
| Unlit | cutout render type | `_ALPHATEST` |
| UI_Unlit | cutout / `_Rect` value | `ALPHACLIP` / `RECTCLIP` |
| PBSMetallic, PBSDualSided | `_BumpMap` / `_MetallicGlossMap` | `_NORMALMAP` / `_METALLICGLOSSMAP` |
| PBSMetallic, PBSDualSided | `_EmissionMap` / `_ParallaxMap` / `_DetailAlbedoMap` | `_EMISSION` / `_PARALLAXMAP` / `_DETAIL_MULX2` |
| TextUnlit, UI_TextUnlit | always / outline size or color / `_Rect` | `MSDF` / `OUTLINE` / `RECTCLIP` |
| UnlitDistanceLerp | cutout | `ALPHA_TEST` |
| Unlit, PBS, UnlitDistanceLerp | vertex-color original name | `_VERTEXCOLORS` / `VERTEXCOLORED` |

Honest limits: presence cannot distinguish every keyword pair.
Mask multiply versus clip is guessed from render type. Emission is
inferred only from an emission map, never from `_EmissionColor`
alone, because resolite learned the color is often white while the
map is black and color-only emission washes surfaces flat white.
Vertex-color and overlay hints come from the original shader name,
derived once on the `ShaderIdentity` value, since nothing in the
property stream carries them. Metallic defaults to 0, not 1, so a
surface whose scalar has not landed does not render as grey metal.

Related bugfixes that rode along: the `_ZWrite` property-id slot
is restored at id 6 (an empty slot let the first unknown property
be eaten as a ZWrite update), the ZWrite mapping is un-inverted,
PBSMetallic includes the cull/ztest/zwrite variant includes it was
missing, visibility is applied at instance creation and mesh
arrival instead of only on signal, texture cache and blend state
survive shader changes, `ImageHelpers` swizzle cases pass the
format they swizzle into, the `UnlitDistanceLerp` alpha-test
branch references `_Cutoff`, and the launch path quotes the host
DLL path so install paths with spaces work.

## Property blocks and RECTCLIP

Unity applies a material property block per renderer material
slot; UIX per-element overrides, including the `_Rect` clip, live
there. Blocks were once read and discarded, which is why UIX
elements did not cull to their clip rect. Godot has no property
blocks, so `PropertyBlockManager` materializes one override
material RID per (material, block) pair: base params first, block
params on top, refreshed in place when either side changes, so
mesh instances never rebind. Rect clipping is keyword-gated, so
`_Rect` presence infers `RECTCLIP` whether it arrives on the
material or only in the block; override materials add the define
in the block case.

## Render spaces

The protocol carries a list of render spaces per frame. Each has
an id, active/overlay/private flags, a root transform, optional
override view transform, and a skybox material asset id. There is
no named world/local/desktop enum; the distinction is flags on
generic spaces. Exactly one active non-overlay space is the world,
and its root transform positions the head output. Active overlay
spaces are the local/dashboard UI, positioned against the head
root transform: position is head position minus the overlay root
position, rotation is head rotation times overlay root rotation,
scale is head scale. Dashboard versus local space is not a data
distinction; it falls out of that formula, putting the overlay
origin at the user's feet while dashboard content placed near the
head lands on the screen. The reference must be the head root, not
the Godot camera node, whose extra rotateY(PI) flip rotated the
whole overlay 180 degrees in yaw. Placeholder root scale and
rotation (zero on a space's first update) mean identity, not
collapse, and are filtered before use. Private spaces select a
private layer in Unity; layers are not implemented here yet.

## Skybox

The host signals the world sky as a material asset id on the
active non-overlay space; Unity assigns that material to
`RenderSettings.skybox`. Godot sky materials must be sky shaders,
so `SkyboxManager` copies the material's known params (`_Color`,
`_SkyTint`, `_GroundColor`, `_Exposure`, and the panorama texture
from `_MainTex` or `_Tex`, preferring `_MainTex`) into
`ResoniteSky.gdshader`: panorama if present, else a tint gradient,
never magenta. The texture entry's RenderingServer RID must be
converted to a RenderingDevice RID before wrapping in `Texture2Drd`;
wrapping the RS RID directly renders magenta. Texture data uploads
replace the underlying RD texture on a stable RS RID, freeing the
claimed RD RID, and uploads do not fire the material change event,
so the claim is re-checked every frame and re-claimed whenever the
converted RID changes. Ambient SH2 is not applied yet, and sky
geometry in the world still renders as geometry.

## Logging

Diagnostic lines (`[ShaderUpload]` per upload, `[RenderSpace]`
state, `[PropertyBlock]` first-seen and `_Rect` values, `[Skybox]`
params) print only with `RENDERITE_GODOT_DEBUG=1`. Loud errors
always print: missing native library, and magenta fallback naming
the shader and variant when known. A normal run is quiet; a debug
run shows exactly what the host sent and how it resolved.

## Known gaps, ranked

1. Enabled variant keywords are still unrecoverable without the
   host metadata keyword list or subprogram keyword-index parsing.
   Presence inference covers the features the ports gate, but
   pairs presence cannot distinguish (overlay depth, polar UV,
   detail scaling, specular setup) stay guessed or lost.
2. Toon is still PBS; xstoon2.0 is the most frequent approximation
   and a toon ramp is the honest port.
3. Texture mipmaps are ignored: uploads create base-level-only
   images, so anisotropic/mipmap filtering has nothing to sample.
4. Sorting order and render queue are ignored, so transparent
   ordering is Godot's guess.
5. Cubemaps, 3D, and render textures are unhandled; the reflection
   approximation uses Godot's environment instead of the host
   cubemap, and private-space layers and ambient SH2 are unapplied.
6. Property blocks on skinned meshes go through the same
   mesh-state path and should work, unverified in game.

## Build and run

Build the native parser once, then run the project as usual. On
Windows:

```
native\shader-identity\build.ps1
```

or manually, which stays supported:

```
cd native\shader-identity
cargo build --release
copy target\release\renderite_shader_identity.dll ..\..\
```

On Linux, `native/shader-identity/build.sh`, or the same steps
with `cp target/release/librenderite_shader_identity.so ../..`.
The renderer looks for the library next to the assembly, in the
working directory (project root from the editor), and in
`native/shader-identity/target/release/`. Without it, bundle paths
cannot resolve and shaders fall back to magenta with a loud log
line; mod-format uploads still work.

Checks, no Resonite needed for the first two:

```
dotnet run --project Tests/ResolverCheck
cargo test --manifest-path native/shader-identity/Cargo.toml
dotnet build -p:RenderitePath=<path-to-Resonite-Renderer>/
```

The harness covers resolution shapes, approximations, identity
hints, native line parsing, missing-library behavior, inference,
and presence value semantics. The full build needs a Resonite
install's Renderite references; in-game rendering remains
verified by running against real Resonite with no mod installed.
