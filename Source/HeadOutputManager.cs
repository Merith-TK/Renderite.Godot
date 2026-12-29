using System;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.Vr;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class HeadOutputManager : Node3D, ILodCamera
{
    public static HeadOutputManager Instance;

    private Viewport _viewport;
    private Camera3D _camera;
    /// <summary>
    /// The camera that draws the window, or null before it's ready
    /// </summary>
    public Camera3D Camera => _camera;
    /// <summary>
    /// The camera the user sees through, the one of the headset in VR. Or null before it's ready
    /// </summary>
    public Camera3D ActiveCamera => IsVRActive ? _xrCamera : _camera;

    /// <summary>
    /// Whether there's a headset. The host decides whether it's used, see IsVRActive
    /// </summary>
    public bool IsXR = false;
    public bool IsVRActive => IsXR && _xrCamera.Current;
    private XROrigin3D _xrOrigin;
    private XRCamera3D _xrCamera;
    private XRInterface _xrInterface;
    private VrInput _vrInput;

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        _viewport = GetViewport();
        _camera = new Camera3D { CullMask = CullMask };
        AddChild(_camera);

        SetupXR();
    }

    private void SetupXR()
    {
        _xrInterface = XRServer.PrimaryInterface;
        if (_xrInterface is null || !_xrInterface.IsInitialized())
        {
            GD.Print("VR: off, desktop only. That's normal if the project runs in regular mode (--xr-mode off). Otherwise there's no headset, or SteamVR isn't the OpenXR runtime, see the messages above that start with OpenXR");
            return;
        }
        var info = _xrInterface.GetSystemInfo();
        GD.Print($"VR: {_xrInterface.GetName()} is running, {info}, {_xrInterface.GetRenderTargetSize()} pixels per eye, {_xrInterface.GetViewCount()} views");
        if (_xrInterface is OpenXRInterface openXR)
        {
            GD.Print($"VR: hand tracking: {openXR.IsHandTrackingSupported()}, notices whether the headset is worn: {openXR.IsUserPresenceSupported()}");
            openXR.UserPresenceChanged += OnPresenceChanged;
            //fingers as if there was no controller in the hand, like unity's WithoutController
            foreach (var hand in (OpenXRInterface.Hand[])[OpenXRInterface.Hand.Left, OpenXRInterface.Hand.Right]) openXR.SetMotionRange(hand, OpenXRInterface.HandMotionRange.Unobstructed);
        }

        IsXR = true;
        //godot doesn't support scaled origins, the size of the user is XRServer.WorldScale instead. so it doesn't follow this node
        _xrOrigin = new XROrigin3D { TopLevel = true };
        AddChild(_xrOrigin);
        _xrCamera = new XRCamera3D { CullMask = CullMask };
        _xrOrigin.AddChild(_xrCamera);
        //adding it makes it the current one, but the desktop is shown until the host says something else
        _camera.Current = true;
        ShowBlack(true);
        _vrInput = new VrInput(_xrInterface);
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        _vrInput?.Stop();
        if (_xrInterface is OpenXRInterface openXR && IsXR) openXR.UserPresenceChanged -= OnPresenceChanged;
    }

    /// <summary>
    /// The host was started for the desktop only. Can be called by any thread
    /// </summary>
    public void DisableXR()
    {
        if (IsXR) Callable.From(StopXR).CallDeferred();
    }
    private void StopXR()
    {
        if (!IsXR) return;
        GD.Print("VR: the host only wants the desktop, stopping it");
        IsXR = false;
        _vrInput.Stop();
        if (_xrInterface is OpenXRInterface openXR) openXR.UserPresenceChanged -= OnPresenceChanged;
        SetViewportXR(false);
        ShowBlack(false);
        _camera.Current = true;
        _xrInterface.Uninitialize();
    }

    public void Handle(FrameSubmitData submitData, RenderSpace renderSpace)
    {
        var rotateY = new Quaternion(Vector3.Up, Mathf.Pi);
        Transform = TransformHelpers.TransformFromTRS(renderSpace.RootPosition, renderSpace.RootRotation * rotateY, renderSpace.RootScale);
        if (renderSpace.OverridePosition)
            Transform = TransformHelpers.TransformFromTRS(renderSpace.OverridenPosition, renderSpace.OverridenRotation * rotateY, renderSpace.OverridenScale);
        _camera.Near = submitData.nearClip;
        _camera.Far = submitData.farClip;
        _camera.Fov = submitData.desktopFOV;

        var vrActive = IsXR && submitData.vrActive && !SessionLost;
        ViewContexts.SetMain((vrActive ? _xrCamera : _camera).GetCameraRid(), renderSpace.ViewPositionIsExternal, CullMask);
        if (IsXR) HandleVR(submitData, renderSpace);
        if (vrActive == _lastVrActive) return;
        _lastVrActive = vrActive;
        GD.Print(vrActive ? "VR: showing the world in the headset" : "VR: showing the desktop view");
        ShowBlack(!vrActive);
        SetViewportXR(vrActive);
        (vrActive ? _xrCamera : _camera).Current = true;
    }
    private bool _lastVrActive;

    private void SetViewportXR(bool enabled)
    {
        if (_viewport.UseXR == enabled) return;
        _viewport.UseXR = enabled;
        //godot (4.8) keeps the size of the headset and one layer per eye here, so nothing could be drawn in the window anymore. it also
        //wouldn't set them again for the next change to VR. setting any scale option, even to the same value, makes it use the window's size
        if (!enabled && _viewport is Window window) window.ContentScaleFactor = window.ContentScaleFactor;
    }

    private SubViewport _black;
    /// <summary>
    /// The headset gets an empty picture while the desktop is shown. Without any, godot prints a message about it every frame
    /// </summary>
    private void ShowBlack(bool enabled)
    {
        if ((_black is not null) == enabled) return;
        if (!enabled)
        {
            //only one viewport can be the one of the headset, and this one is only freed at the end of the frame
            _black.UseXR = false;
            _black.QueueFree();
            _black = null;
            return;
        }
        //nothing is drawn, it's only cleared. transparent because the color would be gray otherwise
        _black = new SubViewport { Disable3D = true, TransparentBg = true, GuiDisableInput = true };
        AddChild(_black);
        _black.UseXR = true;
        //only so there's no warning, that one would be printed every frame too
        RenderingServer.ViewportAttachCamera(_black.GetViewportRid(), _xrCamera.GetCameraRid());
        //it only counts as one for XR once it has some. it sets the real ones itself while it's the current one
        RenderingServer.CameraSetXRProjections(_xrCamera.GetCameraRid(), [Projection.Identity, Projection.Identity]);
    }

    private void HandleVR(FrameSubmitData submitData, RenderSpace renderSpace)
    {
        var rig = GetRig(renderSpace);
        //the size of the user, also moves the eyes apart. like in unity it doesn't change what's too close to be visible for them
        var scale = GetScale(renderSpace.RootScale);
        if (renderSpace.OverridePosition) scale = GetScale(renderSpace.OverridenScale);
        XRServer.WorldScale = scale;
        _xrOrigin.GlobalTransform = rig * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        _xrCamera.Near = Mathf.Max(submitData.nearClip, 0.001f) * GetScale(renderSpace.RootScale);
        _xrCamera.Far = Mathf.Max(submitData.farClip, 0.5f);
        //without SteamVR the host can think it's still in VR. show something useful in the window
        _camera.Transform = submitData.vrActive && SessionLost ? GlobalTransform.AffineInverse() * _xrOrigin.GlobalTransform * _xrCamera.Transform : Transform3D.Identity;
    }

    /// <summary>
    /// The size of the user as one number, unity's renderer takes the same one
    /// </summary>
    private static float GetScale(Vector3 scale) => Mathf.Min(scale.X, Mathf.Min(scale.Y, scale.Z)) <= 1e-8f || !scale.IsFinite() ? 1f : scale.X;

    /// <summary>
    /// Where the floor of the user's room is, without its scale. The host can show the view of something else in VR too, then the room is
    /// moved so that the head is there
    /// </summary>
    private Transform3D GetRig(RenderSpace renderSpace)
    {
        var root = TransformHelpers.TransformFromTR(renderSpace.RootPosition, renderSpace.RootRotation);
        if (!renderSpace.OverridePosition) return root;
        var view = TransformHelpers.TransformFromTR(renderSpace.OverridenPosition, renderSpace.OverridenRotation);
        //the pose in the room, turned like the host's coordinates
        var turn = new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        var head = XRServer.GetTracker("head") is XRPositionalTracker tracker && tracker.GetPose("default") is { } pose ? pose.Transform : Transform3D.Identity;
        head.Origin *= GetScale(renderSpace.OverridenScale);
        return view * (turn * head * turn).AffineInverse();
    }

    /// <summary>
    /// The transform of the user's room, everything in overlay spaces is relative to it
    /// </summary>
    public Transform3D GetRootTransform(RenderSpace renderSpace, bool vrActive)
    {
        if (!vrActive || !IsXR || !renderSpace.OverridePosition) return renderSpace.RootTransform;
        var rig = GetRig(renderSpace);
        return rig.ScaledLocal(Vector3.One * GetScale(renderSpace.OverridenScale));
    }

    /// <summary>
    /// Where the eyes are and what they see. One in desktop mode
    /// </summary>
    public (Transform3D transform, Projection projection)[] GetEyes()
    {
        var camera = ActiveCamera;
        var transform = camera.GlobalTransform.Orthonormalized();
        var size = _viewport.GetVisibleRect().Size;
        var aspect = size.X / Mathf.Max(size.Y, 1f);
        if (IsVRActive)
        {
            var target = _xrInterface.GetRenderTargetSize();
            var offsets = XRServer.GetCameraOffsets("head");
            var projections = XRServer.GetCameraProjections("head", target.X / Mathf.Max(target.Y, 1f), _xrCamera.Near, _xrCamera.Far);
            if (offsets.Count > 0 && offsets.Count == projections.Count)
            {
                var eyes = new (Transform3D, Projection)[offsets.Count];
                for (var i = 0; i < eyes.Length; i++) eyes[i] = (transform * offsets[i], projections[i]);
                return eyes;
            }
        }
        return [(transform, Projection.CreatePerspective(camera.Fov, aspect, camera.Near, camera.Far, false))];
    }

    private const uint CullMask = TransformNode.ScreenMask;
    private uint _lodMask;
    uint ILodCamera.LodMask
    {
        get => _lodMask;
        set
        {
            _lodMask = value;
            ViewContexts.SetLodMask(_camera.GetCameraRid(), value);
            if (_xrCamera is not null) ViewContexts.SetLodMask(_xrCamera.GetCameraRid(), value);
        }
    }
    LodView? ILodCamera.LodView
    {
        get
        {
            var cullMask = ViewContexts.GetCullMask(ActiveCamera.GetCameraRid());
            if (!IsVRActive) return new LodView(_camera.GlobalPosition, Mathf.Tan(Mathf.DegToRad(_camera.Fov) * 0.5f), false, cullMask);
            var projection = GetEyes()[0].projection;
            return new LodView(_xrCamera.GlobalPosition, projection.Y.Y > 0f ? 1f / projection.Y.Y : 1f, false, cullMask);
        }
    }

    /// <summary>
    /// Where the origin of the overlay layer (the dash in desktop mode) is in the world. Unity draws that layer with a second,
    /// orthographic camera that is one unit high, on top of everything. Here it's put right in front of the only camera, scaled
    /// so one unit fills the height of the screen. It's almost flat, so the perspective doesn't show
    /// </summary>
    public Transform3D OverlayTransform
    {
        get
        {
            const float depthScale = 0.001f;
            var camera = _camera.GlobalTransform.Orthonormalized();
            //as close as possible so nothing in the world is in front of it. farther from the origin coordinates are less exact,
            //so it has to be larger there
            var distance = Mathf.Max(_camera.Near * 1.05f, camera.Origin.Length() * 0.001f);
            var height = 2f * distance * Mathf.Tan(Mathf.DegToRad(_camera.Fov) * 0.5f);
            //the overlay is seen along +Z, and the camera looks along -Z
            return camera * new Transform3D(new Basis(new Vector3(-height, 0, 0), new Vector3(0, height, 0),
                new Vector3(0, 0, -distance * depthScale)), new Vector3(0, 0, -distance));
        }
    }

    private bool _sessionBegun;
    private OpenXRInterface.SessionState _sessionState;
    /// <summary>
    /// SteamVR was closed while the game runs. It doesn't come back without a restart
    /// </summary>
    private bool SessionLost => _sessionBegun && _sessionState is OpenXRInterface.SessionState.Idle or OpenXRInterface.SessionState.Stopping
        or OpenXRInterface.SessionState.LossPending or OpenXRInterface.SessionState.Exiting;

    private ulong _sessionStart;
    private bool _presenceWorks;
    /// <summary>
    /// With some headsets SteamVR always says that nobody wears them, for example when their driver can't add its sensor. The host would never
    /// change to VR then. So "not worn" only counts once the sensor has noticed somebody, or changes long after the state the session starts with
    /// </summary>
    private void OnPresenceChanged(bool present)
    {
        _presenceWorks |= present || _sessionBegun && Time.GetTicksMsec() - _sessionStart > 5000;
        GD.Print($"VR: the headset says it's {(present ? "worn" : "not worn")}{(_presenceWorks ? "" : ", ignored until its sensor notices somebody")}");
    }

    public VR_InputsState GetVRInputState()
    {
        if (!IsXR) return new VR_InputsState();
        if (_xrInterface is not OpenXRInterface openXR) return _vrInput.Update(true, true, false);

        var state = openXR.GetSessionState();
        if (state != _sessionState) GD.Print($"VR: session is {state}");
        _sessionState = state;
        if (!_sessionBegun && state is (OpenXRInterface.SessionState.Visible or OpenXRInterface.SessionState.Focused))
        {
            _sessionBegun = true;
            _sessionStart = Time.GetTicksMsec();
        }
        //SteamVR's own menu takes the focus. the headset still counts as worn then, unity's renderer doesn't change to the desktop either
        var visible = state is OpenXRInterface.SessionState.Visible or OpenXRInterface.SessionState.Focused;
        return _vrInput.Update(visible, visible && (openXR.IsUserPresent() || !_presenceWorks), state is OpenXRInterface.SessionState.Visible);
    }

    public void Handle(OutputState state, float delta)
    {
        if (IsXR) _vrInput.Handle(state.vr, delta);
    }
}
