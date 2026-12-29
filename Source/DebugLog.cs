// DebugLog: the one diagnostic-logging gate for the no-mod work.
// Per-upload/space/property-block/skybox lines print only with
// RENDERITE_GODOT_DEBUG=1; loud errors use GD.PrintErr directly.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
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

    // Render-space state lines: one per state change, plus one the
    // first time an overlay root stops being the init placeholder.
    private static readonly Dictionary<int, string> LoggedSpaceStates = new();
    private static readonly HashSet<int> LoggedOverlayRootLive = new();

    public static void LogRenderSpace(RenderSpace space)
    {
        if (!Enabled) return;
        var stateKey = $"{space.IsActive}/{space.IsOverlay}/" +
                       $"{space.IsPrivate}/{space.SkyboxMaterialAssetId}";
        if (LoggedSpaceStates.GetValueOrDefault(space.Id) != stateKey)
        {
            LoggedSpaceStates[space.Id] = stateKey;
            GD.Print($"[RenderSpace] id={space.Id} active={space.IsActive} " +
                     $"overlay={space.IsOverlay} private={space.IsPrivate} " +
                     $"viewExternal={space.ViewPositionIsExternal} " +
                     $"rootPos={space.RootPosition} rootRot={space.RootRotation} " +
                     $"rootScale={space.RootScale} " +
                     $"skyboxMaterial={space.SkyboxMaterialAssetId}");
        }
        if (space.IsOverlay && space.IsActive &&
            !LoggedOverlayRootLive.Contains(space.Id) &&
            (space.RootScale.LengthSquared() > 1e-8f ||
             space.RootPosition.LengthSquared() > 1e-8f ||
             space.RootRotation.LengthSquared() > 1e-8f))
        {
            LoggedOverlayRootLive.Add(space.Id);
            GD.Print($"[RenderSpace] overlay id={space.Id} root live " +
                     $"rootPos={space.RootPosition} rootRot={space.RootRotation} " +
                     $"rootScale={space.RootScale}");
        }
    }
}
