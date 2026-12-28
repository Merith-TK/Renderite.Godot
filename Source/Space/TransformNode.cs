using System;
using System.Collections.Generic;
using Godot;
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

    private void UpdateLayer()
    {
        var parent = GetParent() as TransformNode;
        var layer = ForcedLayer ?? parent?.Layer;
        var cameras = ((parent?._cameraMask ?? 0) | _includedCameras) & ~_excludedCameras;
        var excluded = IsExcluded || (parent?._isExcludedInTree ?? false);
        var mask = cameras | layer switch
        {
            LayerType.Hidden => 0,
            LayerType.Overlay => OverlayMask,
            _ => excluded ? ExcludedMask : IsPrivate ? PrivateMask : DefaultMask,
        };
        if (layer == Layer && cameras == _cameraMask && excluded == _isExcludedInTree && mask == LayerMask) return;
        Layer = layer;
        _cameraMask = cameras;
        _isExcludedInTree = excluded;
        LayerMask = mask;
        LayerChanged.Invoke(this);
        foreach (var child in GetChildren())
            if (child is TransformNode node) node.UpdateLayer();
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
