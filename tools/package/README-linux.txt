Renderite.Godot @VERSION@
An unofficial, work-in-progress renderer for Resonite. Linux support is experimental. Please don't report problems with it to the Resonite team.

You need Resonite, installed with Steam. Mods aren't needed, but if you have ResoniteModLoader, it's loaded too.

1. Start Resonite normally once, it downloads the .NET runtime it needs.
2. Start ./Renderite.Godot.x86_64. It starts Resonite by itself, so don't start that too.

Without VR:             ./Renderite.Godot.x86_64 --xr-mode off --resoniteargs -Screen
Resonite elsewhere:     ./Renderite.Godot.x86_64 --resonitepath "$HOME/Games/Resonite"
Arguments for Resonite: put them last, after --resoniteargs

To go back, start Resonite normally.

Source code: https://github.com/dfgHiatus/Renderite.Godot/tree/@COMMIT@
It's under the LGPL 2.1. The licences of everything in here are in the folder "licenses".
