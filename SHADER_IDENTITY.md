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
crash the renderer. Fresnel itself is not in the hand-ported library
yet, so that one shader still renders magenta, now with its name in
the log instead of silence.

Tests: Rust unit tests 4/4 (non-UnityFS rejection, truncated bundle,
variant suffix, synthetic payload); CLI against the real sample
above, plus corrupt/truncated inputs failing cleanly; C ABI verified
end to end; C# resolver harness 21 checks, 0 failures, including
faked Rust results and missing-library behavior. The full Godot .NET
project still cannot build in the Linux experiment environment (its
references come from a Resonite install), so the P/Invoke wiring is
compile-checked only through the standalone harness, not in the game.

## Bottom line

The mod was compensating for identity, not shader code. Identity is
recoverable renderer-side from the bundle the stock host already
points at, so the mod requirement can go away for naming. Keywords
are the remaining fidelity gap: the Rust UnityFS parser Zach
proposed now recovers name/container/variant exactly (above), and
enabled keywords need the metadata keyword list or subprogram
keyword-index parsing on top of it.
