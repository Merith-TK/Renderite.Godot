using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Splats;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// A picture of everything behind a filter, such as the blur behind the dash's popups. Unity takes a copy of the screen at the time
/// the filter is drawn, but godot only has one from before anything transparent, and UI is always transparent. So everything
/// with a lower sorting order is drawn again to a texture of its own, for as long as there's a filter. Only for cameras that draw
/// selected objects, in the world filters use godot's copy
/// </summary>
public class FilterBackdrop
{
    public readonly Rid Viewport = RenderingServer.ViewportCreate();
    public readonly Rid Camera = RenderingServer.CameraCreate();
    /// <summary>
    /// The bit in the layer mask for what this draws
    /// </summary>
    public readonly uint Mask;

    private uint _sourceMask;
    private int _order;
    private MaterialInstance[] _materials = [];
    private (Rid parent, int width, int height, bool transparent, Rid environment) _state;

    public FilterBackdrop(uint mask)
    {
        Mask = mask;
        RenderingServer.CameraSetCullMask(Camera, mask);
        SplatCameras.SetCullMask(Camera, mask);
        RenderingServer.ViewportSetUseHdr2D(Viewport, true); //linear, like render textures
        RenderingServer.ViewportSetScenario(Viewport, Main.Scenario);
        RenderingServer.ViewportAttachCamera(Viewport, Camera);
        RenderingServer.ViewportSetUpdateMode(Viewport, RenderingServer.ViewportUpdateMode.Always);
    }

    /// <param name="filters">What uses this, all with the same sorting order</param>
    /// <param name="sourceMask">The bit of the camera that draws the filters</param>
    /// <param name="parent">The viewport to draw this before</param>
    public void Set(MeshInstance[] filters, uint sourceMask, Rid parent, int width, int height, bool transparent, Rid environment)
    {
        _sourceMask = sourceMask;
        _order = filters[0].SortingOrder;
        var materials = filters.SelectMany(i => i.Materials).Where(i => i?.Shader?.IsFilter ?? false).Distinct().ToArray();
        foreach (var material in _materials.Except(materials)) material.SetBackdrop(new Rid());
        foreach (var material in materials) material.SetBackdrop(RenderingServer.ViewportGetTexture(Viewport));
        _materials = materials;

        var state = (parent, width, height, transparent, environment);
        if (state == _state) return;
        _state = state;
        RenderingServer.ViewportSetParentViewport(Viewport, parent);
        RenderingServer.ViewportSetSize(Viewport, width, height);
        RenderingServer.ViewportSetTransparentBackground(Viewport, transparent);
        RenderingServer.CameraSetEnvironment(Camera, environment);
        RenderingServer.ViewportSetActive(Viewport, true);
    }

    public void Free()
    {
        foreach (var material in _materials) material.SetBackdrop(new Rid());
        RenderingServer.FreeRid(Viewport);
        SplatCameras.Remove(Camera);
        RenderingServer.FreeRid(Camera);
    }

    private static bool _any;
    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void Update(ICollection<RenderSpace> spaces)
    {
        if (!_any && MeshInstance.Filters.Count == 0) return;
        var backdrops = spaces.SelectMany(i => i.Cameras).SelectMany(i => i.UpdateBackdrops()).ToArray();
        if (!_any && backdrops.Length == 0) return;
        _any = backdrops.Length > 0;
        foreach (var mesh in spaces.SelectMany(i => i.Meshes.Concat(i.SkinnedMeshes)))
        {
            uint mask = 0;
            foreach (var backdrop in backdrops)
                if ((mesh.Base.LayerMask & backdrop._sourceMask) != 0 && mesh.SortingOrder < backdrop._order) mask |= backdrop.Mask;
            mesh.BackdropMask = mask;
        }
    }
}
