# Shader identity without the mod: what `ShaderUpload.file` actually holds

AI disclosure: this note and the experiment it describes were written by
Lantern (a Muse Spark agent) at Zach's direction on 2026-12-28, on the
branch `muse/no-mod-shader-identity`. It is a brute-force experiment,
meant to be taken apart. Updated 2026-12-28 after a real no-mod run
on Windows and a real cache bundle parsed by the Rust parser in
`native/shader-identity/`; what remains unverified is listed at the end.

## The question

Renderite.Godot has required a ResoniteModLoader mod
([Renderite.Godot.Patches](https://github.com/Frozenreflex/Renderite.Godot.Patches))
"to fix shaders". Zach's idea: the mod only alters data as it is sent,
so a renderer-side conversion layer should be able to read what
Resonite sends anyway and convert it into what the Godot shaders can
use, mapping anything unsupported to a generic shader. This note
documents what the unpatched data actually is, because nobody in the
conversation knew.

## What the mod does (read directly, one file)

The whole mod is one Harmony transpiler on
`Shader.LoadTargetVariant` in FrooxEngine. It replaces the value
stored into `ShaderUpload.file` with:

```
<ShaderName> <keyword> <keyword> ...
```

for example `PBSMetallic _NORMALMAP _EMISSION`. The name comes from
`shader.Metadata.SourceFile.FileName` with `.shader` stripped; the
keywords come from decoding `shader.VariantIndex` against
`shader.Metadata.UniqueKeywords`. The Godot side then splits that
string, looks up `Resources/Shaders/<ShaderName>.gdshader`, and
prepends one `#define` per keyword.

So the mod is not fixing shader code. It is smuggling **shader
identity plus enabled variant keywords** through a field that
otherwise holds something else.

## What the field holds unpatched

`ShaderUpload` is a Renderite.Shared asset command with exactly two
payload fields: `assetId` and `file`, documented in the shared source
as "File containing this shader".

Evidence for what stock FrooxEngine puts in `file`:

- The mod replaces the store entirely and never reads the original
  value, which means the original is not a name-plus-keywords string
  the renderer could have parsed.
- Renderide, an independent Rust/wgpu Renderite renderer, documents
  the stock behavior in its shader routing code: "The stock host
  sends an on-disk shader AssetBundle path in `ShaderUpload::file`.
  Routing reads that bundle, extracts the Shader object's
  `m_Container` asset filename, and maps that filename to an embedded
  WGSL stem." Their bundle parser notes the file may be a cache
  directory, a Unity YAML asset, an AssetBundle, or a serialized
  `.assets` file, and that the usual cache case yields a container
  entry like `.../ui_unlit.shader`.
- That matches the Unity renderer this protocol was built for: it
  loads the compiled shader variant from a Unity AssetBundle on disk,
  so the host sends it a path, not a name.

Conclusion: **unpatched, `ShaderUpload.file` is a filesystem path to a
Unity AssetBundle (or similar serialized file) containing the compiled
target variant of the shader.** Identity is not in the string; it is
inside the file the string points at.

## Is identity recoverable renderer-side? Yes, with caveats

The bundle at that path contains the shader's container entry
(`.../<name>.shader`) and/or its ShaderLab name. Reading the file and
extracting that name recovers the same identity the mod was
smuggling, with no host-side patch. That is what
`Source/Assets/ShaderIdentityResolver.cs` on this branch does:

1. Mod format (`Name KW...`) or a bare library name: used as before,
   keywords applied. The mod becomes optional, not required.
2. A path whose file name carries the shader stem: matched directly.
3. A path to a readable bundle: strings-scanned for a `.shader`
   container entry or a `Shader "..."` declaration, normalized
   (`ui_unlit` becomes `UI_Unlit`), matched against the hand-ported
   library in `Resources/Shaders/`.
4. An unported shader from a recognizable family (PBS, UI, text,
   unlit, toon) is approximated by its nearest ported cousin and
   logged as an approximation, so the scene stays readable.
5. Anything else gets `Resources/Shaders/Fallback.gdshader`, a loud
   magenta checker: visible, obviously a placeholder, never
   invisible. Before this branch, an unimplemented shader left
   `BaseShader` null, which is the broken/invisible outcome.

Every upload logs one line with the raw `file` value, the resolved
name, how it was resolved, and the keywords seen. That log is the
instrument for the first real-Resonite test: it shows exactly what
stock FrooxEngine sends on a real machine.

## Keywords are the hard part, and this branch does not fake them

The mod's second gift was the enabled keyword set, decoded from
`VariantIndex` host-side. Renderer-side, a serialized Unity Shader
lists **every** keyword the shader uses (that is what
`UniqueKeywords` in the metadata is), not only the enabled ones.
Applying every keyword found in the bundle would enable mutually
exclusive variants at once (`_ALPHATEST_ON` and `_ALPHABLEND_ON` are
in the same variant group in the PBSMetallic metadata example in
WRITING_SHADERS.md).

So the resolver reports bundle keywords in the log but does not apply
them. A PBS material without `_NORMALMAP`/`_EMISSION` defines still
renders its albedo and lighting; it looks like something, which is
the bar for this experiment. Setting the environment variable
`RENDERITE_GODOT_APPLY_BUNDLE_KEYWORDS=1` applies them anyway, as a
brute-force knob to see what breaks.

Recovering enabled keywords properly means parsing the bundle for
real: UnityFS blocks, the SerializedFile, the Shader object's
subprograms and their keyword indices. That is exactly the kind of
self-contained conversion a Rust GDExtension is good at (the resolite
precedent), and the resolver's contract (string in, name plus
keywords out, no Godot or Renderite types) is shaped so that swap
does not touch MaterialManager.

## What was tested, and what was not

Tested without Resonite (`Tests/ShaderIdentityResolverCheck`, 15
checks, 0 failures): mod format, bare name, bundle container entry,
stem normalization, family approximation, unknown-shader fallback,
ShaderLab name, empty/null, and a `resdb:///` hash shape, which is
**not** resolvable renderer-side today and lands in the fallback.
Note on hashes: the PBSMetallic hash in WRITING_SHADERS.md
(`l7mJJ-tb5w3jxrflBDYaY7aOlxY`) is the source file's hash inside the
shader zip, and `https://assets.resonite.com/<that hash>` returns
404; it is not a fetchable asset hash, so "fetch metadata by hash"
is not a route with the data available here.

Not verified, needs real Resonite on a Windows machine with **no mod
installed**:

- The exact unpatched `file` values stock FrooxEngine sends (path
  shape, cache location, per-variant or per-shader bundle).
- Whether bundle strings appear in the clear or the UnityFS blocks
  are LZ4-compressed, which would defeat the strings scan and make
  the proper UnityFS parse (Rust extension) necessary, not optional.
- Whether the bundle contains one variant or all of them, which
  decides whether enabled keywords are recoverable from subprogram
  data at all.
- That the scene actually renders recognizably end to end. The full
  Godot .NET project also could not be built in the experiment
  environment: its references (`Renderite.Shared.dll` and friends)
  come from a Resonite install, which the Linux VM does not have.
  The resolver itself is dependency-free and fully tested standalone.

## Real-bundle findings (2026-12-28, Windows run + Rust parser)

Zach ran this branch against real Resonite with no patches mod. The
scene rendered (geometry, avatar, material colors) with every shader
on the magenta fallback: roughly ninety uploads, every `file` a cache
path under `AppData/Local/Temp/Yellow Dog Man Studios/Resonite/Cache/`,
zero resolved by the strings scan. That settled the compression
question: identity strings are not in the clear, so a real UnityFS
parser is necessary, not optional.

One cache bundle from that run was parsed by the Rust parser now in
`native/shader-identity/` (sample not committed; it is Resonite game
data. Size 7459 bytes, sha256
`bcab014626cf9f2861f970dc4c20a1b2dbdafcce18983608c82edc832c815824`):

```
name:             fresnel
container:        assets/staging/2/standalonewindows64/5nt82zfuruvi6zvzg1iluq29wuc_00000040/fresnel.shader
variant:          00000040
keywords_present: INSTANCING_ON UNITY_SINGLE_PASS_STEREO
unity_version:    2019.4.19f1
```

Format facts, verified by parsing it:

- UnityFS version 7, header padded to a 16-byte boundary, Unity
  2019.4.19f1. Header flags `0x43`: blocks+directory info combined,
  blocks-info compression type 3 (LZ4HC).
- One data block, flags `0x41`: compression type 1 (LZMA), 7330 bytes
  compressed to a 60392-byte serialized file. Unity LZMA blocks carry
  a 5-byte props+dict header and no uncompressed-size field; the size
  comes from the block table. The parser also handles none/LZ4/LZ4HC
  blocks and blocks-info-at-end, for bundles that differ.
- After decompression the container entry is a plain string, exactly
  as Renderide described. Name, container, and variant suffix recover
  exactly. The sample is the **Fresnel** shader, variant `0x40`.
- Enabled keywords still do not recover from the bundle alone. The
  only keyword-shaped strings present are `INSTANCING_ON` and
  `UNITY_SINGLE_PASS_STEREO` (instancing/stereo plumbing, not variant
  keywords like `_NORMALMAP`). The variant suffix is an index into
  the metadata `UniqueKeywords` list, which lives host-side; without
  that list, `0x40` cannot be decoded into enabled keywords. So
  keywords remain reported-not-applied, and closing that gap needs
  either the metadata list renderer-side or subprogram keyword-index
  parsing against a known keyword universe. Name recovery, the thing
  the mod was actually for, is done.

Wiring: the Rust crate is a plain library + CLI + C ABI cdylib. The
C# renderer calls it via P/Invoke (`Source/Assets/NativeShaderIdentity.cs`)
rather than a GDExtension, because the renderer is already a Godot
.NET project and C# can load a cdylib directly. Missing library or
unparseable bundle returns null and the resolver falls through to the
strings scan, then the magenta fallback; identity recovery can never
crash the renderer. Fresnel itself was not in the hand-ported library
at that point, so that one shader still rendered magenta, with its
name in the log instead of silence (see inventory section below).

Tests: Rust unit tests 4/4 (non-UnityFS rejection, truncated bundle,
variant suffix, synthetic payload); CLI against the real sample
above, plus corrupt/truncated inputs failing cleanly; C ABI verified
end to end; C# resolver harness 21 checks, 0 failures, including
faked Rust results and missing-library behavior. The full Godot .NET
project still cannot build in the Linux experiment environment (its
references come from a Resonite install), so the P/Invoke wiring is
compile-checked only through the standalone harness, not in the game.

## Inventory: 90 real bundles from one home session (2026-12-28)

Zach collected the 90 shader cache bundles named in his no-mod run
log (zip 1.55MB; bundles themselves are Resonite game data and are
not committed — names, variants, and hashes below are the record).
The Rust CLI parsed all 90 with zero errors. 33 distinct shader
names. Before this change: 52 bundles exact library matches, 22
family approximations, 16 magenta fallback. Cross-checked against
the run log line for line: same names, same statuses. After the
explicit approximations below: 52 exact, 38 approximation, 0
fallback **for this inventory** — other worlds will contain other
shaders, and unknown names still land on the magenta fallback.

| Shader (bundle name) | Bundles | Before | After this change | Variants seen | Container hash segment |
|---|---:|---|---|---:|---|
| unlit | 19 | exact Unlit | exact Unlit | 19 | `slj-d-1qomas-okbwdfvlhqrzh8` (staging/53) |
| pbsmetallic | 18 | exact PBSMetallic | exact PBSMetallic | 18 | `l7mjj-tb5w3jxrflbdyay7aolxy` (staging/28) |
| ui_unlit | 7 | exact UI_Unlit | exact UI_Unlit | 7 | `_oihxca9di3c5izmq4llkjtsvao` (staging/82) |
| projection360 | 4 | fallback (magenta) | approx Projection360 | 4 | `aidlwhwjxd0ztqjqjpt7daaldcq` (staging/50) |
| ui_textunlit | 4 | exact UI_TextUnlit | exact UI_TextUnlit | 4 | `ny0m2vmykp6aixf-ldvhzd_llk8` (staging/81) |
| fresnel | 3 | fallback (magenta) | approx Fresnel | 3 | `5nt82zfuruvi6zvzg1iluq29wuc` (staging/2) |
| overlayunlit | 3 | approx Unlit | approx Unlit | 3 | `jvgxtt9uz2u5poqcnnzsvjiqisy` (staging/7) |
| xstoon2.0 | 3 | approx PBSMetallic | approx PBSMetallic | 3 | `8qlwjeyxctb8ar9prrtesvy-cr8` (staging/0) |
| pbsintersect | 2 | approx PBSMetallic | approx PBSMetallic | 2 | `nxcoyhc2mleewzoobhr8zr4vyhq` (staging/24) |
| pbsspecular | 2 | approx PBSMetallic | approx PBSMetallic | 2 | `kgnuo2cv-cwm0nji2rakleogjgy` (staging/41) |
| pbstriplanar | 2 | approx PBSMetallic | approx PBSMetallic | 2 | `1j8dcz7vcnayszsweb0bpulvpgq` (staging/44) |
| textunlit | 2 | exact TextUnlit | exact TextUnlit | 2 | `vcbqiynfuzs2c3la15armhdavqy` (staging/79) |
| blur_perobject | 1 | fallback (magenta) | approx Blur | 1 | `knb82lp7ripptfitvyc1ucqx8hy` (staging/59) |
| legacycirclesegment | 1 | fallback (magenta) | approx UI_Unlit | 1 | `ggnvs06qdpy8qoghtc1s03mgt88` (staging/76) |
| matcap | 1 | fallback (magenta) | approx Matcap | 1 | `est8iopqahejjbhgmxcdm1bff5s` (staging/4) |
| overlayfresnel | 1 | fallback (magenta) | approx Fresnel | 1 | `xb6xnx3i-airt7nrcoh23butn7s` (staging/6) |
| pbscolorsplat | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `z6mvtfphdcgwbsjvj1q3shygsh8` (staging/10) |
| pbsdualsidedtransparent | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `t998niqbwnlycodttuzyzqy4tng` (staging/22) |
| pbsintersectspecular | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `ens5g9zaqrxs_yf6bzqqy6wwayk` (staging/25) |
| pbslerp | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `98trqimffon9eyrwxlgh5_g3hku` (staging/26) |
| pbslerpspecular | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `68j57mlkzurol72nsyryc2jxgcs` (staging/27) |
| pbsrim | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `swgtu8uje0afivkqt-z2ok6awfu` (staging/31) |
| pbsrimtransparent | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `dqw_ldqmlzdnkwi-xjpcmaxwhcm` (staging/33) |
| pbsrimtransparentzwrite | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `5bf1afm-cw13jltsn5ped88cycg` (staging/35) |
| proceduralskybox | 1 | fallback (magenta) | approx ProceduralSkybox | 1 | `lmgpvtw5e0cxcrixjzvl9gw2m1u` (staging/75) |
| reflection | 1 | fallback (magenta) | approx Reflection | 1 | `oxbuueq6rmsu7iisqt_2uyer3ai` (staging/51) |
| refract | 1 | fallback (magenta) | approx Refract | 1 | `f9xjuopx-lx72futzxvkipc3spo` (staging/0) |
| ui_circlesegment | 1 | approx UI_Unlit | approx UI_Unlit | 1 | `0ix8i7ewboanewmdpxc0idd5zku` (staging/80) |
| unlitdistancelerp | 1 | exact UnlitDistanceLerp | exact UnlitDistanceLerp | 1 | `dp9olfdntuitcsaq2fbzapuq7q8` (staging/78) |
| uvrect | 1 | exact UVRect | exact UVRect | 1 | `tqn6i8lirokff_1eq2-rflmzkmi` (staging/57) |
| wireframe | 1 | fallback (magenta) | approx Wireframe | 1 | `kuricpk6tlwokdx5m5guywnwhde` (staging/54) |
| wireframedoublesided | 1 | fallback (magenta) | approx Wireframe | 1 | `nzwpir5hdsmgu9d8c27ghbvsunu` (staging/55) |
| xstoon2.0_outlined | 1 | approx PBSMetallic | approx PBSMetallic | 1 | `estoq7-ecdy7mtz_hjdc4owao1u` (staging/1) |

### Variant and container-hash findings

- Every bundle for a given shader shares one container hash segment
  and one `assets/staging/<n>/` index (table, last column): the
  hash is stable per shader across all variants seen, e.g.
  `l7mjj-tb5w3jxrflbdyay7aolxy` for every pbsmetallic variant. That
  makes the hash segment a second identity key — identity could be
  recovered from the container path alone even if the `.shader`
  leaf name were missing, and a name/hash mismatch would be a loud
  signal something changed upstream. (Note the pbsmetallic hash
  differs from the WRITING_SHADERS.md source-file hash only in
  case: `l7mjj-tb5w3jxrflbdyay7aolxy` vs `l7mJJ-tb5w3jxrflBDYaY7aOlxY`
  — same string lowercased. So the container hash segment is the
  shader source hash, lowercased, which also explains why fetching
  it from assets.resonite.com 404s: it identifies the source file
  inside the shader zip, not a fetchable asset.)
- Variant suffixes are distinct per bundle in this set: 90 bundles,
  90 distinct (shader, variant) pairs, no duplicates. Multi-variant
  shaders and their variant indices:

- unlit: `00000802`, `00002800`, `00002801`, `00002802`, `00002803`, `0000280b`, `00002820`, `00002822`, `0000282a`, `00002a00`, `00002a02`, `00002a03`, `00002a04`, `00002a08`, `00002a0a`, `00002a22`, `00002a2a`, `00002a42`, `00002b22`
- pbsmetallic: `00000000`, `00000001`, `00000004`, `00000010`, `00000014`, `00000040`, `00000080`, `00000082`, `00000088`, `00000090`, `00000094`, `00000098`, `000000c0`, `000000c8`, `000000d0`, `00000190`, `00000198`, `000001c0`
- ui_unlit: `00000000`, `00000004`, `00000006`, `0000000c`, `00000014`, `00000044`, `00000054`
- projection360: `00010a20`, `00020a02`, `00020a08`, `00020a20`
- ui_textunlit: `00000001`, `00000003`, `00000007`, `00000011`
- fresnel: `00000000`, `00000040`, `00000440`
- overlayunlit: `00000140`, `00000150`, `00000151`
- xstoon2.0: `00000002`, `00000008`, `00000020`
- pbsintersect: `00000000`, `00000002`
- pbsspecular: `00000000`, `000002c0`
- pbstriplanar: `00000040`, `00000041`
- textunlit: `00000001`, `00000003`

- Variant index vs keyword count: no correlation recoverable from
  the bundle alone. `keywords_present` is only ever
  `INSTANCING_ON UNITY_SINGLE_PASS_STEREO` (79 bundles) or
  `UNITY_SINGLE_PASS_STEREO` (11), regardless of variant value, so
  the plumbing strings do not encode the variant. The variant
  values themselves look like keyword bitmasks (small integers,
  sparse bits: pbsmetallic 0x00..0x1c0, unlit clustered around
  0x2800/0x2a00), consistent with an index into the host-side
  `UniqueKeywords` list — bit positions mean nothing without that
  list. One pattern worth noting: unlit variants almost all carry
  bits 0x800/0x2000/0x2800, suggesting a few keywords are nearly
  always on for that shader; decoding which still needs the list.

### Explicit approximations added from this inventory

The 11 fallback names (16 bundles) all have simple semantics, so
each got an honest stand-in, logged as approximation and never as
an exact port. New shader files in `Resources/Shaders/`, each
headed APPROXIMATION with its guesses stated: `Fresnel` (fresnel,
overlayfresnel — rim glow from view angle), `Wireframe` (wireframe,
wireframedoublesided — Godot wireframe render mode; Forward+/Mobile
only, Compatibility draws solid without
`set_debug_generate_wireframes`), `Matcap` (view-normal texture
sample; declares both `_MainTex` and `_Tex` since the host property
name is unverified), `Projection360` (equirect panorama by world
view direction; same dual-texture guess), `ProceduralSkybox`
(gradient sky, Unity-style property names guessed), `Reflection`
(Godot environment reflection via metallic/low-roughness; not the
host cubemap), `Refract` (screen offset by normal, fixed strength).
Two names map to existing cousins: `blur_perobject` to `Blur`,
`legacycirclesegment` to `UI_Unlit`. The mapping table lives in
`ShaderIdentityResolver.ExplicitApproximations`; these names are
deliberately not in `LibraryShaders`, so logs keep saying
approximation.

Still only approximated, ranked by frequency in this inventory, for
real porting work later: xstoon2.0 (3, currently PBSMetallic — a
toon ramp is the honest port), overlayunlit (3, Unlit — overlay
depth behavior lost), pbsintersect / pbsspecular / pbstriplanar
(2 each, PBSMetallic — specular/triplanar/intersection terms lost),
then the single-bundle PBS variants (pbslerp, pbslerpspecular,
pbsrim, pbsrimtransparent, pbsrimtransparentzwrite,
pbsintersectspecular, pbscolorsplat, pbsdualsidedtransparent),
xstoon2.0_outlined, and ui_circlesegment (UI_Unlit — circle mask
lost).

Verification for this change: C# resolver harness 32 checks, 0
failures (was 21; every explicit mapping checked through the faked
Rust path, unknown names still fall back); Rust unit tests 4/4; the
seven new shaders load and render in a scratch Godot 4.8
Compatibility project with runtime variant defines prepended, no
shader errors (Fresnel rim visible; Wireframe solid in
Compatibility as documented above; Forward+ could not be tested in
the Linux environment, software Vulkan crashes there). In-game
verification still needs Zach's Windows run: expect zero magenta in
the same home, with `[ShaderUpload]` lines reading e.g.
`-> Fresnel via rust-unityfs-family-approximation` and
`-> Projection360 via rust-unityfs-family-approximation` where the
wall and sky were magenta before.

## Bottom line

The mod was compensating for identity, not shader code. Identity is
recoverable renderer-side from the bundle the stock host already
points at, so the mod requirement can go away for naming. Keywords
are the remaining fidelity gap: the Rust UnityFS parser Zach
proposed now recovers name/container/variant exactly (above), and
enabled keywords need the metadata keyword list or subprogram
keyword-index parsing on top of it.
