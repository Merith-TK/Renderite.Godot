using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.Splats;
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

    public bool IsXR = false;
    public bool IsVRActive => IsXR && _xrCamera.Current;
    private XROrigin3D _xrOrigin;
    private XRCamera3D _xrCamera;
    private List<XRController3D> _controllers = new();

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        _viewport = GetViewport();
        _camera = new Camera3D { CullMask = CullMask };
        AddChild(_camera);

        SplatCameras.SetCullMask(_camera.GetCameraRid(), CullMask);

        IsXR = XRServer.PrimaryInterface is not null;

        if (IsXR)
        {
            _xrOrigin = new XROrigin3D();
            AddChild(_xrOrigin);

            _xrCamera = new XRCamera3D { CullMask = CullMask };
            _xrOrigin.AddChild(_xrCamera);
            SplatCameras.SetCullMask(_xrCamera.GetCameraRid(), CullMask);

            _controllers.Add(new XRController3D
            {
                Tracker = "left_hand",
                Pose = "default"
            });
            _controllers.Add(new XRController3D
            {
                Tracker = "right_hand",
                Pose = "default"
            });
            _xrOrigin.AddChild(_controllers[0]);
            _xrOrigin.AddChild(_controllers[1]);
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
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

        if (IsXR)
        {
            _xrCamera.Near = submitData.nearClip;
            _xrCamera.Far = submitData.farClip;

            var vrActive = submitData.vrActive;
            _viewport.UseXR = vrActive;
            _xrCamera.Current = vrActive;
            _camera.Current = !vrActive;
        }
    }

    private const uint CullMask = TransformNode.ScreenMask;
    private uint _lodMask;
    uint ILodCamera.LodMask
    {
        get => _lodMask;
        set
        {
            _lodMask = value;
            _camera.CullMask = CullMask | value;
            if (IsXR) _xrCamera.CullMask = CullMask | value;
        }
    }
    LodView? ILodCamera.LodView
    {
        get
        {
            if (!IsVRActive) return new LodView(_camera.GlobalPosition, Mathf.Tan(Mathf.DegToRad(_camera.Fov) * 0.5f), false, CullMask);
            var size = _viewport.GetVisibleRect().Size;
            var projection = XRServer.PrimaryInterface.GetProjectionForView(0, size.X / Mathf.Max(size.Y, 1f), _xrCamera.Near, _xrCamera.Far);
            return new LodView(_xrCamera.GlobalPosition, projection.Y.Y > 0f ? 1f / projection.Y.Y : 1f, false, CullMask);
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

    public VR_InputsState GetVRInputState()
    {
        if (!IsXR)
            return new VR_InputsState();
        return new VR_InputsState
        {
            userPresentInHeadset = true,
            headsetState = new HeadsetState
            {
                isTracking = true,
                position = _xrCamera.Position.ToRenderiteZflip(),
                rotation = _xrCamera.Quaternion.ToRenderiteZflip(),
                connectionType = HeadsetConnection.Wired,
                headsetManufacturer = "Godot",
                headsetModel = "Godot"
            },
            // TODO: Make a huge ass map of all the controller types and buttons, and handle skeletons, and multiple devices, and trackers... (I told you it's gonna be tedious)
            controllers = _controllers.Select(controller =>
                    (VR_ControllerState)new IndexControllerState
                    {
                        side = controller.GetTrackerHand() == XRPositionalTracker.TrackerHand.Left ? Chirality.Left : Chirality.Right,
                        isDeviceActive = true,
                        isTracking = true,
                        position = controller.Position.ToRenderiteZflip(),
                        rotation = controller.Quaternion.ToRenderiteZflip(),
                        deviceID = controller.Name,
                        deviceModel = "knuckles",
                        hasBoundHand = true,
                        handPosition = controller.Position.ToRenderiteZflip(),
                        handRotation = controller.Quaternion.ToRenderiteZflip(),
                        trigger = controller.GetFloat("trigger"),
                        triggerClick = controller.IsButtonPressed("trigger_click"),
                        grip = controller.GetFloat("grip"),
                        gripClick = controller.IsButtonPressed("grip_click"),
                        joystickRaw = controller.GetVector2("primary").ToRenderite()
                    }).ToList(),
            hands = _controllers.Select(controller =>
                new HandState
                {
                    uniqueId = controller.Name + "_hand",
                    chirality = controller.GetTrackerHand() == XRPositionalTracker.TrackerHand.Left ? Chirality.Left : Chirality.Right,
                    isDeviceActive = true,
                    isTracking = true,
                    tracksMetacarpals = false,
                    confidence = 1f,
                    wristPosition = controller.Position.ToRenderiteZflip(),
                    wristRotation = controller.Quaternion.ToRenderiteZflip(),
                    segmentPositions = Enumerable.Repeat(Vector3.Zero.ToRenderite(), 31).ToList(),
                    segmentRotations = Enumerable.Repeat(Quaternion.Identity.ToRenderite(), 31).ToList(),
                }).ToList(),
        };
    }
}
