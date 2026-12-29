// DebugLog: the one diagnostic-logging gate for the no-mod work.
// Per-upload/space/property-block/skybox lines print only with
// RENDERITE_GODOT_DEBUG=1; loud errors use GD.PrintErr directly.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using Godot;

namespace Renderite.Godot.Source;

public static class DebugLog
{
    public static readonly bool Enabled =
        System.Environment.GetEnvironmentVariable("RENDERITE_GODOT_DEBUG") == "1";

    public static void Print(string message)
    {
        if (Enabled) GD.Print(message);
    }

}
