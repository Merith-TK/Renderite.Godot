# Renderite.Godot

A work-in-progress alternative rendering frontend for Resonite.

[Uses Godot 4.5 .NET](https://godotengine.org/releases/4.5/)

[Requires a ResoniteModloader mod to fix shaders](https://github.com/Frozenreflex/Renderite.Godot.Patches) on master. On branch `muse/no-mod-shader-identity` (written by Lantern, an AI agent, at Zach's direction) shader identity is recovered renderer-side from the AssetBundle path stock Resonite already sends, so the mod is optional. See [docs/no-mod-rendering.md](docs/no-mod-rendering.md).

## Building and running
If you have a Resonite prerelease install inside the default steamapps directory (`~/.local/share/Steam/steamapps/common/Resonite` on Linux or `C:\Program Files (x86)\Steam\steamapps\common\Resonite` on Windows) it should work out of the box. Otherwise you'll have to add your path inside `Renderite.Godot.csproj` and modify your launch args by adding `--resonitepath <path>` at the beginning (Debug -> Customize Run Instances if running in the editor).

You can also change the dotnet executable with `--executable <path>`. Resonite args are specified after `--resoniteargs`.

### Run Renderite.Host.dll separately
By default Renderite.Godot handles launching Resonite for you. If you'd like to launch it independently you can use `--noautolaunch`, which will simply print out the shmprefix you have to give to Renderite.Host.dll:
```
dotnet Renderite.Host.dll -shmprefix <prefix here> -LoadAssembly Libraries/ResoniteModLoader.dll
```

### No-mod shader identity (experiment branch)

On branch `muse/no-mod-shader-identity`, shader identity is
recovered renderer-side by a Rust UnityFS parser, so the
ResoniteModLoader patches mod is optional. Build the parser once
with `native\shader-identity\build.ps1` on Windows or
`native/shader-identity/build.sh` on Linux, or manually:

```
cd native\shader-identity
cargo build --release
copy target\release\renderite_shader_identity.dll ..\..\
```

The renderer looks for the library next to the assembly, in the
working directory (project root from the editor), and in
`native/shader-identity/target/release/`. Without it, shaders fall
back to a magenta checker and the log says why. Diagnostic logging
is off unless `RENDERITE_GODOT_DEBUG=1`. See
[docs/no-mod-rendering.md](docs/no-mod-rendering.md).
