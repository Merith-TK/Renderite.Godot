using System.Collections.Generic;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Draws renderers differently for some cameras (TransformOverrideInstance, MaterialOverrideInstance). Unity changes the scene before
/// each camera draws, but in godot all of them draw the same scene. So such a renderer has a copy for each context where it's
/// different, only the cameras of that context see it, and only the others see the original. There are only copies for
/// contexts that are drawn in the current frame. What nobody sees isn't drawn or skinned
/// </summary>
//TODO: lights, particles and cameras on a moved node stay where they are
public static class ViewOverrides
{
    private static readonly HashSet<MeshInstance> Overridden = [];
    private static readonly List<MeshInstance> Finished = [];

    /// <summary>
    /// Has to be called when the overrides of a renderer may have changed
    /// </summary>
    public static void Invalidate(MeshInstance mesh)
    {
        if (mesh.Initialized && !mesh.IsCopy && (mesh.OverriddenContexts != 0 || mesh.Copies.Count > 0)) Overridden.Add(mesh);
    }

    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void Update()
    {
        var viewsChanged = ViewContexts.Update();
        if (Overridden.Count == 0) return;
        foreach (var mesh in Overridden)
        {
            if (!mesh.Initialized || mesh.OverriddenContexts is not (not 0 and var contexts))
            {
                if (mesh.Initialized) mesh.SetContexts(ViewContexts.All, true, false);
                Finished.Add(mesh);
                ClearCopies(mesh, 0);
                continue;
            }
            mesh.SetContexts(~contexts, (contexts & ViewContexts.Bit(ViewContexts.Main)) == 0, viewsChanged);
            var needed = mesh.InstanceValid && mesh.Base.IsVisibleInTree() ? contexts & ViewContexts.ActiveContexts : 0;
            ClearCopies(mesh, needed);
            for (var context = RenderingContext.UserView; context <= RenderingContext.RenderToAsset; context++)
            {
                if ((needed & ViewContexts.Bit(context)) == 0) continue;
                if (!mesh.Copies.TryGetValue(context, out var copy)) mesh.Copies[context] = copy = mesh.CreateCopy(context);
                copy.UpdateCopy();
                copy.SetContexts(ViewContexts.Bit(context), context == ViewContexts.Main, viewsChanged);
            }
        }
        foreach (var mesh in Finished) Overridden.Remove(mesh);
        Finished.Clear();
    }

    /// <param name="needed">The contexts whose copies are kept</param>
    public static void ClearCopies(MeshInstance mesh, uint needed)
    {
        if (mesh.Copies.Count == 0) return;
        foreach (var (context, copy) in mesh.Copies)
        {
            if ((needed & ViewContexts.Bit(context)) != 0) continue;
            mesh.Copies.Remove(context);
            copy.Cleanup();
        }
    }
}
