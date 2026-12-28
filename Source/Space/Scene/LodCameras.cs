using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// What a camera needs to choose the level of a LodGroupInstance
/// </summary>
/// <param name="HalfHeight">Half of the visible height one unit in front of the camera, or anywhere if it's orthographic</param>
/// <param name="CullMask">What it draws, without its LodMask</param>
public readonly record struct LodView(Vector3 Position, float HalfHeight, bool Orthographic, uint CullMask);

/// <summary>
/// A camera that draws LOD groups. Every camera that can see the default layer has to be one, otherwise objects are missing in it
/// when another camera sees a different level of them
/// </summary>
public interface ILodCamera
{
    /// <summary>
    /// Null while it draws nothing
    /// </summary>
    LodView? LodView { get; }
    /// <summary>
    /// A bit in the layer mask only this camera has. Starts as 0, assigned when it's needed and has to be added to the cull mask
    /// </summary>
    uint LodMask { get; set; }
}

/// <summary>
/// The cameras of the current frame, and which of them see a renderer. Godot can only hide an object from some cameras with its layer
/// mask. So as long as all of them agree it keeps the normal one, otherwise it gets the bits of the ones that see it
/// </summary>
public static class LodCameras
{
    /// <summary>
    /// One bit for each camera in a visibility value
    /// </summary>
    public const int Limit = 16;
    public const uint All = uint.MaxValue;

    private static readonly List<(ILodCamera camera, LodView view)> Current = [];
    private static readonly List<(ILodCamera camera, uint cullMask)> Previous = [];
    private static readonly Dictionary<ILodCamera, uint> Masks = new();
    private static bool _outOfMasksWarned;

    public static int Count => Current.Count;
    public static LodView GetView(int index) => Current[index].view;

    /// <summary>
    /// Returns whether visibility values from the last frame mean something else now
    /// </summary>
    /// <param name="cameras">The first one is the main camera</param>
    public static bool Set(IEnumerable<ILodCamera> cameras)
    {
        Current.Clear();
        foreach (var camera in cameras)
        {
            if (Current.Count == Limit) break;
            if (camera.LodView is { } view) Current.Add((camera, view));
        }
        var changed = Current.Count != Previous.Count;
        for (var i = 0; i < Current.Count && !changed; i++) changed = Current[i].camera != Previous[i].camera || Current[i].view.CullMask != Previous[i].cullMask;
        if (!changed) return false;
        Previous.Clear();
        foreach (var (camera, view) in Current) Previous.Add((camera, view.CullMask));
        return true;
    }

    /// <summary>
    /// The layer mask for something that isn't visible to every camera
    /// </summary>
    /// <param name="mask">Its normal mask</param>
    /// <param name="visible">A bit for each camera</param>
    public static uint Restrict(uint mask, uint visible)
    {
        if (visible is 0 or All) return visible & mask;
        bool any = false, all = true;
        for (var i = 0; i < Current.Count; i++)
        {
            if ((Current[i].view.CullMask & mask) == 0) continue;
            var sees = (visible & 1u << i) != 0;
            any |= sees;
            all &= sees;
        }
        if (!any) return 0;
        if (all) return mask;
        uint result = 0;
        for (var i = 0; i < Current.Count; i++)
        {
            var (camera, view) = Current[i];
            if ((view.CullMask & mask) == 0) continue;
            if (camera.LodMask == 0) AssignMask(camera);
            if ((visible & 1u << i) == 0) continue;
            if (camera.LodMask == 0) return mask; //two levels at the same time are better than none
            result |= camera.LodMask;
        }
        return result;
    }
    private static void AssignMask(ILodCamera camera)
    {
        var mask = CameraInstance.TakeMask();
        if (mask == 0)
        {
            if (!_outOfMasksWarned) GD.PushWarning("Too many cameras see different levels of LOD groups, some objects show several at once");
            _outOfMasksWarned = true;
            return;
        }
        camera.LodMask = mask;
        Masks[camera] = mask;
    }

    /// <summary>
    /// Call this when a camera is removed
    /// </summary>
    public static void Release(ILodCamera camera)
    {
        Current.RemoveAll(i => i.camera == camera);
        if (!Masks.Remove(camera, out var mask)) return;
        CameraInstance.ReturnMask(mask);
        camera.LodMask = 0;
    }
}
