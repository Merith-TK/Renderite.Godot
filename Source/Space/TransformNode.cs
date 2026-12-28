using System;
using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class TransformNode : Node3D
{
    public event Action<TransformNode> GlobalTransformChanged = _ => { };
    public event Action<TransformNode> ParentChanged = _ => { };
    public event Action<TransformNode> LayerChanged = _ => { };

    /// <summary>
    /// Null is the normal layer. Hidden is only drawn by cameras that select it, and overlay is drawn on top of the screen instead of in the world, see
    /// HeadOutputManager.OverlayTransform. Inherited from the parent unless ForcedLayer is set
    /// </summary>
    public LayerType? Layer { get; private set; }
    public LayerType? ForcedLayer
    {
        get;
        set
        {
            field = value;
            UpdateLayer();
        }
    }
    /// <summary>
    /// Godot's layer mask for everything on this node: which cameras draw it. The main camera draws DefaultMask and OverlayMask,
    /// cameras that only draw some objects have a bit of their own (CameraInstance), and draw them even if they're hidden
    /// </summary>
    public uint LayerMask { get; private set; } = DefaultMask;
    /// <summary>
    /// LayerMask without the exceptions for cameras that leave this out (ExcludeFrom)
    /// </summary>
    public uint FullLayerMask { get; private set; } = DefaultMask;
    public const uint DefaultMask = 1;
    public const uint OverlayMask = 2;
    /// <summary>
    /// What only the user should see (the dash for example), so not in mirrors and pictures
    /// </summary>
    public const uint PrivateMask = 4;
    /// <summary>
    /// What isn't in the reflection probe that's currently rendered. The main camera still draws it
    /// </summary>
    public const uint ExcludedMask = 8;
    /// <summary>
    /// Nothing is on this layer. It tells shaders that a reflection probe is being rendered, see ResoniteProbes.gdshaderinc
    /// </summary>
    public const uint ProbeCameraMask = 1u << 31;
    /// <summary>
    /// Everything on the screen
    /// </summary>
    public const uint ScreenMask = DefaultMask | OverlayMask | PrivateMask | ExcludedMask;

    /// <summary>
    /// Whether it belongs to a private render space, see PrivateMask
    /// </summary>
    public bool IsPrivate
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdateLayer();
        }
    }
    /// <summary>
    /// See ExcludedMask, also applies to all children
    /// </summary>
    public bool IsExcluded
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdateLayer();
        }
    }
    private bool _isExcludedInTree;

    private uint _cameraMask;
    private uint _includedCameras;
    private uint _excludedCameras;
    /// <param name="mask">The camera's bit</param>
    /// <param name="visible">Whether the camera draws this node and its children, null to inherit it from the parent</param>
    public void SetCameraMask(uint mask, bool? visible)
    {
        _includedCameras &= ~mask;
        _excludedCameras &= ~mask;
        if (visible is true) _includedCameras |= mask;
        if (visible is false) _excludedCameras |= mask;
        UpdateLayer();
    }

    /// <summary>
    /// Hides this node and its children from a camera that draws everything else
    /// </summary>
    /// <param name="exclusion">The camera's bit, see ViewContexts.Set</param>
    public void ExcludeFrom(uint exclusion, bool excluded)
    {
        _exclusions = excluded ? _exclusions | exclusion : _exclusions & ~exclusion;
        ViewContexts.SetHasExclusions(this, _exclusions != 0);
        UpdateLayer();
    }
    private uint _exclusions;
    private uint _exclusionsInTree;

    /// <summary>
    /// The transform from the host, relative to the parent
    /// </summary>
    public RenderTransform Pose { get; private set; } = new() { rotation = new RenderQuaternion(0, 0, 0, 1), scale = new RenderVector3(1, 1, 1) };
    public void SetPose(RenderTransform pose)
    {
        Pose = pose;
        Transform = pose.ToGodot();
    }

    private readonly List<TransformOverrideInstance> _overrides = [];
    /// <summary>
    /// Has to be called when an override of this node is added, changed or removed
    /// </summary>
    public void SetOverride(TransformOverrideInstance item, bool active)
    {
        if (!active) _overrides.Remove(item);
        else if (!_overrides.Contains(item)) _overrides.Add(item);
        UpdateLayer();
    }
    /// <summary>
    /// The contexts in which this node or a parent is somewhere else, see ViewContexts.Bit
    /// </summary>
    public uint OverriddenContexts { get; private set; }
    /// <summary>
    /// Where this node is for the cameras of a context
    /// </summary>
    public Transform3D GetGlobalTransform(RenderingContext context)
    {
        if ((OverriddenContexts & ViewContexts.Bit(context)) == 0) return GlobalTransform;
        var local = Transform;
        foreach (var item in _overrides)
        {
            if (item.Context != context) continue;
            local = item.Apply(Pose).ToGodot();
            break;
        }
        return GetParent() switch
        {
            TransformNode parent => parent.GetGlobalTransform(context) * local,
            Node3D parent => parent.GlobalTransform * local,
            _ => local,
        };
    }

    /// <param name="force">Whether to update the children even if nothing changed here</param>
    public void UpdateLayer(bool force = false)
    {
        var parent = GetParent() as TransformNode;
        var layer = ForcedLayer ?? parent?.Layer;
        var cameras = ((parent?._cameraMask ?? 0) | _includedCameras) & ~_excludedCameras;
        var excluded = IsExcluded || (parent?._isExcludedInTree ?? false);
        var overridden = parent?.OverriddenContexts ?? 0;
        foreach (var item in _overrides) overridden |= ViewContexts.Bit(item.Context);
        var exclusions = (parent?._exclusionsInTree ?? 0) | _exclusions;
        var fullMask = cameras | layer switch
        {
            LayerType.Hidden => 0,
            LayerType.Overlay => OverlayMask,
            _ => excluded ? ExcludedMask : IsPrivate ? PrivateMask : DefaultMask,
        };
        var mask = exclusions == 0 ? fullMask : ViewContexts.Restrict(fullMask, ViewContexts.All, exclusions);
        if (!force && layer == Layer && cameras == _cameraMask && excluded == _isExcludedInTree && mask == LayerMask && fullMask == FullLayerMask
            && overridden == OverriddenContexts && exclusions == _exclusionsInTree) return;
        Layer = layer;
        _cameraMask = cameras;
        _isExcludedInTree = excluded;
        LayerMask = mask;
        FullLayerMask = fullMask;
        OverriddenContexts = overridden;
        _exclusionsInTree = exclusions;
        LayerChanged.Invoke(this);
        foreach (var child in GetChildren())
            if (child is TransformNode node) node.UpdateLayer(force);
    }

    public override void _Ready()
    {
        base._Ready();
        SetNotifyTransform(true);
    }
    public void InvokeParentChanged()
    {
        UpdateLayer();
        ParentChanged.Invoke(this);
    }
    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged) GlobalTransformChanged.Invoke(this);
    }
}
