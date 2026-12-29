Renderite.Godot @VERSION@
Linux support is experimental. An unofficial, work-in-progress renderer for Resonite. Please don't report problems with it to the Resonite team.

You need Resonite (installed with Steam) and ResoniteModLoader:
  https://github.com/resonite-modding-group/ResoniteModLoader

1. Copy mod/Renderite.Godot.Patches.dll to the rml_mods folder in Resonite's folder.
2. Start Resonite normally once, it downloads the .NET runtime it needs.
3. Start ./Renderite.Godot.x86_64. It starts Resonite by itself, so don't start that too.

Without VR:             ./Renderite.Godot.x86_64 --xr-mode off --resoniteargs -Screen
Resonite elsewhere:     ./Renderite.Godot.x86_64 --resonitepath "$HOME/Games/Resonite"
Arguments for Resonite: put them last, after --resoniteargs

To go back, start Resonite normally. The mod does nothing then.

Source code: https://github.com/dfgHiatus/Renderite.Godot/tree/@COMMIT@
Source code of the mod: @MOD@
Both are under the LGPL 2.1. The licences of everything in here are in the folder "licenses".
