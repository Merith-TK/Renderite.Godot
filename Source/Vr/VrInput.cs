using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;

namespace Renderite.Godot.Source.Vr;

/// <summary>
/// Tells the host about the headset, controllers, hands and trackers. It expects what unity's renderer gets from SteamVR, but this uses
/// OpenXR, whose poses are at other places of the controllers.
/// All poses are in meters relative to the tracking space, the host adds the scale of the user
/// </summary>
public class VrInput
{
    private readonly XRInterface _interface;
    private readonly Controller[] _controllers;
    private readonly List<(XRPositionalTracker tracker, TrackerState state)> _trackers = [];
    private readonly Dictionary<string, TrackerState> _trackerStates = new();
    private bool _trackersChanged = true;

    private readonly VR_InputsState _state = new()
    {
        headsetState = new HeadsetState { connectionType = HeadsetConnection.Wired, batteryLevel = -1f, rotation = Quaternion.Identity.ToRenderiteZflip() },
        controllers = [],
        hands = [],
        trackers = [],
    };

    public VrInput(XRInterface xrInterface)
    {
        _interface = xrInterface;
        //the host decides by the name of the model whether to use SteamLink, it can't be null
        var info = xrInterface.GetSystemInfo();
        _state.headsetState.headsetManufacturer = "OpenXR";
        _state.headsetState.headsetModel = info.TryGetValue("OpenXRSystemName", out var name) ? name.AsString() : xrInterface.GetName().ToString();
        var steam = info.TryGetValue("XRRuntimeName", out var runtime) && runtime.AsString().StartsWith("SteamVR");
        _controllers = [new Controller(Chirality.Left, steam), new Controller(Chirality.Right, steam)];
        XRServer.TrackerAdded += OnTrackersChanged;
        XRServer.TrackerRemoved += OnTrackersChanged;
    }
    private bool _stopped;
    private void OnTrackersChanged(StringName name, long type) => _trackersChanged = true;

    /// <summary>
    /// Godot's events must not reach an object that's gone
    /// </summary>
    public void Stop()
    {
        if (_stopped) return;
        _stopped = true;
        XRServer.TrackerAdded -= OnTrackersChanged;
        XRServer.TrackerRemoved -= OnTrackersChanged;
    }

    /// <param name="active">Otherwise godot keeps the last poses and buttons, they'd be stuck</param>
    /// <param name="present">Whether somebody wears the headset. The host only changes between desktop and VR on its own if it knows that</param>
    /// <param name="dashboardOpen">Whether the runtime's own menu is open</param>
    public VR_InputsState Update(bool active, bool present, bool dashboardOpen)
    {
        _state.userPresentInHeadset = present;
        _state.dashboardOpen = dashboardOpen;

        var head = _state.headsetState;
        var headTracker = XRServer.GetTracker("head") as XRPositionalTracker;
        //this one always has a pose, at the origin before anything is tracked
        head.isTracking = active && TryGetPose(headTracker, "default", out _)
            && (_interface is not OpenXRInterface || headTracker.GetPose("default").TrackingConfidence is not XRPose.TrackingConfidenceEnum.None);
        TryGetPose(headTracker, "default", out var pose);
        if (head.isTracking) (head.position, head.rotation) = Convert(pose);

        foreach (var controller in _controllers) controller.Update(_state, active);

        if (_trackersChanged) FindTrackers();
        foreach (var (tracker, state) in _trackers)
        {
            state.isTracking = active && TryGetPose(tracker, "default", out pose);
            if (!state.isTracking) continue;
            (state.position, state.rotation) = Convert(pose);
            //godot has one for each possible role, but only those with a pose exist
            if (_state.trackers.Contains(state)) continue;
            _state.trackers.Add(state);
            GD.Print($"VR: tracker {state.uniqueId}");
        }
        return _state;
    }

    private const string TrackerPrefix = "/user/vive_tracker_htcx/role/";
    private void FindTrackers()
    {
        _trackersChanged = false;
        foreach (var (_, state) in _trackers) state.isTracking = false;
        _trackers.Clear();
        foreach (var (name, value) in XRServer.GetTrackers((int)XRServer.TrackerType.Controller))
        {
            if (!name.AsString().StartsWith(TrackerPrefix) || value.AsGodotObject() is not XRPositionalTracker tracker) continue;
            //unity uses the serial number, OpenXR only tells the role that's set in SteamVR. so they have to be calibrated again
            var id = "OpenXR " + name.AsString()[TrackerPrefix.Length..];
            if (!_trackerStates.TryGetValue(id, out var state))
            {
                _trackerStates[id] = state = new TrackerState { uniqueId = id, batteryLevel = -1f, rotation = Quaternion.Identity.ToRenderiteZflip() };
            }
            _trackers.Add((tracker, state));
        }
    }

    private static bool TryGetPose(XRPositionalTracker tracker, StringName name, out Transform3D transform)
    {
        transform = Transform3D.Identity;
        if (tracker?.GetPose(name) is not { HasTrackingData: true } pose) return false;
        transform = pose.Transform;
        return transform.IsFinite();
    }

    //godot's tracking space looks along -Z, unity's along +Z
    private static (RenderVector3, RenderQuaternion) Convert(Transform3D transform) =>
        (transform.Origin.ToRenderiteZflip(), transform.Basis.GetRotationQuaternion().ToRenderiteZflip());

    private float _painPhase;
    /// <summary>
    /// Vibrates the controllers, with the formulas of unity's renderer
    /// </summary>
    public void Handle(VR_OutputState state, float delta)
    {
        if (state is null) return;
        var left = state.leftController;
        var right = state.rightController;
        var pain = Mathf.Max(left?.hapticState.pain ?? 0f, right?.hapticState.pain ?? 0f);
        _painPhase = (_painPhase + Mathf.Tau * delta * Mathf.Lerp(4f / 3f, 7f / 3f, Mathf.Clamp(pain, 0f, 1f))) % (Mathf.Pi * 4f);
        Vibrate("left_hand", left);
        Vibrate("right_hand", right);
    }

    private void Vibrate(string tracker, VR_ControllerOutputState state)
    {
        if (state is null || XRServer.GetTracker(tracker) is null) return;
        var point = state.hapticState;
        float amplitude = 0f, frequency = 0f, weight = 0f;
        void Add(float strength, float addedAmplitude, float addedFrequency)
        {
            amplitude += addedAmplitude * strength;
            frequency += addedFrequency * strength;
            weight += strength;
        }

        static float Lerp(float a, float b, float t) => Mathf.Lerp(a, b, Mathf.Clamp(t, 0f, 1f));
        Add(point.force, point.force, Lerp(20f, 160f, point.force));
        Add(point.vibration, Mathf.Clamp(point.vibration * 20f, 0f, 1f), Lerp(5f, 320f, point.vibration));
        //a heartbeat
        var beat = Mathf.Sin(_painPhase * 0.5f) >= 0f ? Mathf.Pow(Mathf.Abs(Mathf.Sin(_painPhase)), 0.25f) : 0f;
        var pain = Mathf.Pow(Mathf.Max(point.pain, 0f), 0.25f);
        Add(point.pain, beat * pain + GD.Randf() * pain * 0.2f, Lerp(60f + beat * 80f, 80f + beat * 120f, point.pain));
        var temperature = Mathf.Abs(point.temperature / 100f);
        Add(temperature, temperature * GD.Randf(), Lerp(5f, 200f, temperature));

        if (weight > 0f && !Mathf.IsZeroApprox(amplitude))
            _interface.TriggerHapticPulse("haptic", tracker, frequency / weight, Mathf.Clamp(amplitude / weight, 0f, 1f), 0.05, 0);
        if (state.vibrateTime > 0.0) _interface.TriggerHapticPulse("haptic", tracker, 20, 1, state.vibrateTime, 0);
    }

    /// <summary>
    /// One hand with its controller. The host never forgets a controller and can't change its type, so another kind gets another id
    /// </summary>
    private class Controller(Chirality side, bool steam)
    {
        private readonly bool _left = side is Chirality.Left;
        private readonly StringName _trackerName = side is Chirality.Left ? "left_hand" : "right_hand";
        private readonly StringName _handName = side is Chirality.Left ? "/user/hand_tracker/left" : "/user/hand_tracker/right";
        private readonly Dictionary<string, VR_ControllerState> _states = new();
        private VR_ControllerState _state;
        private Transform3D _aimToHost;
        private string _profile;
        private HandState _hand;
        private bool _checked, _wristChecked;

        public void Update(VR_InputsState state, bool active)
        {
            var tracker = XRServer.GetTracker(_trackerName) as XRPositionalTracker;
            //stays empty or ends with "none" until the runtime knows what it is
            if (tracker?.Profile is { } profile && profile.StartsWith("/interaction_profiles/") && !profile.EndsWith("/none") && profile != _profile) SetProfile(state, profile);
            if (_state is not null)
            {
                _state.isDeviceActive = true;
                var hasPose = TryGetPose(tracker, "aim", out var aim);
                _state.isTracking = active && hasPose;
                if (_state.isTracking) (_state.position, _state.rotation) = Convert(aim * _aimToHost);
                UpdateInputs(active ? tracker : null);
                if (_state is IndexControllerState && _state.isTracking && !_checked) CheckOffset(tracker, aim);
            }
            UpdateHand(state, active);
        }

        private void SetProfile(VR_InputsState state, string profile)
        {
            _profile = profile;
            if (_state is not null)
            {
                _state.isDeviceActive = false;
                _state.isTracking = false;
            }
            var kind = profile[(profile.LastIndexOf('/') + 1)..];
            if (!_states.TryGetValue(kind, out _state))
            {
                _states[kind] = _state = CreateState(kind);
                _state.deviceID = $"OpenXR {(_left ? "left" : "right")} {kind}";
                _state.deviceModel = kind;
                _state.side = side;
                _state.bodyNode = _left ? BodyNode.LeftController : BodyNode.RightController;
                _state.hasBoundHand = true;
                _state.batteryLevel = -1f;
                state.controllers.Add(_state);
            }
            _aimToHost = GetAimOffset(_state).AffineInverse();
            if (_state is TouchControllerState) _aimToHost *= TouchOffset(_left ? 1f : -1f);
            GD.Print($"VR: {(_left ? "left" : "right")} controller is {profile}, used as {_state.GetType().Name}");
        }

        /// <summary>
        /// Where the host thinks the hand is relative to the controller, used while the fingers aren't tracked. From unity's renderer,
        /// except for the index controllers, which always have tracked fingers there. This is where their wrist is with an open hand
        /// </summary>
        private VR_ControllerState CreateState(string kind)
        {
            var mirror = _left ? 1f : -1f;
            var hand = new RenderVector3(-0.034f * mirror, 0.0365f, -0.1647f);
            VR_ControllerState state;
            RenderQuaternion rotation;
            switch (kind)
            {
                case "touch_controller":
                    state = new TouchControllerState { model = TouchControllerModel.QuestAndRiftS };
                    hand = new RenderVector3(-0.04f * mirror, -0.025f, -0.1f);
                    rotation = LookRotation(new Vector3(-0.087f, 0f, 0.996f), new Vector3(-0.992f, -0.087f, -0.087f) * mirror);
                    break;
                case "vive_controller":
                    state = new ViveControllerState();
                    hand = new RenderVector3(-0.02f * mirror, 0f, -0.16f);
                    rotation = LookRotation(new Vector3(0f, 0f, 1f), new Vector3(-0.766f * mirror, 0.643f, 0f));
                    break;
                default:
                    //the names of the actions are the same for all, so others work too, with a pose that's a bit off
                    if (kind != "index_controller") GD.PushWarning($"VR: {kind} isn't supported yet, it's treated like an index controller. Its position and buttons can be wrong");
                    state = new IndexControllerState();
                    rotation = LookRotation(new Vector3(0.04f * mirror, -0.71f, 0.71f), new Vector3(-0.98f * mirror, 0.1f, 0.16f));
                    break;
            }
            (state.handPosition, state.handRotation) = (hand, rotation);
            return state;
        }
        /// <summary>
        /// Unity's Quaternion.LookRotation
        /// </summary>
        private static RenderQuaternion LookRotation(Vector3 forward, Vector3 up)
        {
            forward = forward.Normalized();
            var right = up.Cross(forward).Normalized();
            return new Basis(right, forward.Cross(right), forward).GetRotationQuaternion().ToRenderiteLiteral();
        }

        /// <summary>
        /// The aim pose of OpenXR relative to the raw pose of SteamVR, which unity's renderer uses. SteamVR has them in the json files of its
        /// controller models, as "openxr_aim" or "tip"
        /// </summary>
        private Transform3D GetAimOffset(VR_ControllerState state)
        {
            var mirror = _left ? 1f : -1f;
            return state switch
            {
                TouchControllerState => Offset(0.007f * mirror, -0.0389f, 0.0095f, -39.4f, 0f),
                ViveControllerState => Offset(0f, -0.01f, -0.007f, 1.282f, 0f),
                _ => Offset(0.006f * mirror, -0.015f, 0.02f, -40f, -5f * mirror),
            };
        }
        private static Transform3D Offset(float x, float y, float z, float angleX, float angleY) =>
            new(new Basis(Vector3.Up, Mathf.DegToRad(angleY)) * new Basis(Vector3.Right, Mathf.DegToRad(angleX)), new Vector3(x, y, z));

        /// <summary>
        /// For these controllers unity's renderer turns SteamVR's raw pose into the one of the oculus runtime, which the host was made for
        /// </summary>
        private static Transform3D TouchOffset(float mirror)
        {
            var rotation = new Basis(Vector3.Right, Mathf.DegToRad(-45f));
            return new Transform3D(rotation, -(rotation * new Vector3(-0.01f * mirror, 0.04f, -0.03f)));
        }

        /// <summary>
        /// SteamVR shows how its poses really relate to each other, so a wrong assumption is seen in the log
        /// </summary>
        private void CheckOffset(XRPositionalTracker tracker, Transform3D aim)
        {
            if (!TryGetPose(tracker, "grip", out var grip)) return;
            _checked = true;
            var expected = GetAimOffset(_state).AffineInverse() * Offset(0f, -0.015f, 0.13f, 15.392f, _left ? -2.071f : 2.071f);
            var actual = aim.AffineInverse() * grip;
            var angle = Mathf.RadToDeg(expected.Basis.GetRotationQuaternion().AngleTo(actual.Basis.GetRotationQuaternion()));
            GD.Print($"VR: pose of the {(_left ? "left" : "right")} controller differs by {expected.Origin.DistanceTo(actual.Origin) * 100f:0.0} cm and {angle:0.0} degrees from what's expected");
        }

        private bool _gripped, _gripTouched;
        private void UpdateInputs(XRPositionalTracker tracker)
        {
            float Value(StringName name) => tracker?.GetInput(name) is { VariantType: Variant.Type.Float } value ? value.AsSingle() : 0f;
            bool Pressed(StringName name) => tracker?.GetInput(name) is { VariantType: Variant.Type.Bool } value && value.AsBool();
            RenderVector2 Axis(StringName name) => (tracker?.GetInput(name) is { VariantType: Variant.Type.Vector2 } value ? value.AsVector2() : Vector2.Zero).ToRenderite();

            switch (_state)
            {
                case IndexControllerState index:
                    //like Resonite's bindings for SteamVR: grabbing needs some force, just closing the hand is only a touch
                    index.grip = _profile.EndsWith("index_controller") ? Value("grip_force") : Value("grip");
                    index.gripClick = _gripped = index.grip >= (_gripped ? 0.25f : 0.3f);
                    index.gripTouch = _gripTouched = index.grip > (_gripTouched ? 0f : 0.01f);
                    index.buttonA = Pressed("ax_button");
                    index.buttonAtouch = Pressed("ax_touch");
                    index.buttonB = Pressed("by_button");
                    index.buttonBtouch = Pressed("by_touch");
                    index.trigger = Value("trigger");
                    index.triggerTouch = Pressed("trigger_touch");
                    index.triggerClick = Pressed("trigger_click");
                    index.joystickRaw = Axis("primary");
                    index.joystickTouch = Pressed("primary_touch");
                    index.joystickClick = Pressed("primary_click");
                    index.touchpad = Axis("secondary");
                    index.touchpadTouch = Pressed("secondary_touch");
                    index.touchpadPress = Pressed("secondary_click");
                    index.touchpadForce = index.touchpadPress ? 1f : 0f; //TODO: the action map has no action for the force
                    break;
                case TouchControllerState touch:
                    touch.start = Pressed("menu_button");
                    touch.buttonXA = Pressed("ax_button");
                    touch.buttonXA_touch = Pressed("ax_touch");
                    touch.buttonYB = Pressed("by_button");
                    touch.buttonYB_touch = Pressed("by_touch");
                    touch.grip = Value("grip");
                    touch.gripClick = Pressed("grip_click");
                    touch.thumbrestTouch = Pressed("secondary_touch");
                    touch.trigger = Value("trigger");
                    touch.triggerTouch = Pressed("trigger_touch");
                    touch.triggerClick = Pressed("trigger_click");
                    touch.joystickRaw = Axis("primary");
                    touch.joystickTouch = Pressed("primary_touch");
                    touch.joystickClick = Pressed("primary_click");
                    break;
                case ViveControllerState vive:
                    vive.grip = Pressed("grip_click");
                    vive.app = Pressed("menu_button");
                    vive.trigger = Value("trigger");
                    vive.triggerHair = vive.trigger > 0.1f;
                    vive.triggerClick = Pressed("trigger_click");
                    vive.touchpad = Axis("primary");
                    vive.touchpadTouch = Pressed("primary_touch");
                    vive.touchpadClick = Pressed("primary_click");
                    break;
            }
        }

        private const int Segments = BodyNode.LeftPinky_Tip - BodyNode.LeftThumb_Metacarpal + 1;
        //godot turns the joints for its own skeletons, turning them again undoes it
        private static readonly Basis JointAdjustment = new(new Quaternion(0f, -Mathf.Sqrt(0.5f), Mathf.Sqrt(0.5f), 0f));
        /// <summary>
        /// SteamVR's wrist for OpenXR points away from the base of the middle finger, which is beside it. That's 24 to 29 degrees off the
        /// wrist unity's renderer gets, depending on how closed the hand is, and all fingers are relative to it. The bases of the middle
        /// and little finger never move relative to each other, so the line between them shows where the wrist has to point
        /// </summary>
        private Transform3D CorrectWrist(Transform3D wrist, Vector3 middle, Vector3 little)
        {
            const float lineAngle = 2.42f; //of that line in SteamVR's skeleton, relative to the side of unity's wrist
            var mirror = _left ? 1f : -1f;
            var line = wrist.Basis.Inverse() * (middle - little);
            if (!line.IsFinite() || new Vector2(line.X, line.Z).IsZeroApprox()) return wrist;
            var angle = Mathf.Atan2(-line.Z, line.X * mirror) - Mathf.DegToRad(lineAngle);
            return new Transform3D(wrist.Basis * new Basis(Vector3.Up, angle * mirror), wrist.Origin);
        }

        /// <summary>
        /// The wrist of index controllers has a fixed place, so a wrong assumption is seen in the log
        /// </summary>
        private void CheckWrist(Transform3D original, Transform3D corrected)
        {
            _wristChecked = true;
            var controller = _state.rotation.ToGodotLiteral();
            var expected = (controller * _state.handRotation.ToGodotLiteral()).Normalized();
            float Difference(Transform3D wrist) => Mathf.RadToDeg(expected.AngleTo(Convert(wrist).Item2.ToGodotLiteral()));
            var position = _state.position.ToGodotLiteral() + controller * _state.handPosition.ToGodotLiteral();
            GD.Print($"VR: wrist of the {(_left ? "left" : "right")} hand differs by {position.DistanceTo(_hand.wristPosition.ToGodotLiteral()) * 100f:0.0} cm and {Difference(corrected):0.0} degrees from what's expected, {Difference(original):0.0} without the correction");
        }

        private void UpdateHand(VR_InputsState state, bool active)
        {
            var tracker = XRServer.GetTracker(_handName) as XRHandTracker;
            var tracked = active && tracker is { HasTrackingData: true };
            if (_hand is null)
            {
                if (!tracked) return;
                GD.Print($"VR: fingers of the {(_left ? "left" : "right")} hand are tracked");
                _hand = new HandState
                {
                    uniqueId = _left ? "OpenXR left hand" : "OpenXR right hand",
                    chirality = side,
                    tracksMetacarpals = true,
                    confidence = 1f,
                    segmentPositions = [.. new RenderVector3[Segments]],
                    segmentRotations = [.. Enumerable.Repeat(Quaternion.Identity.ToRenderiteLiteral(), Segments)],
                };
                state.hands.Add(_hand);
            }
            _hand.isDeviceActive = tracked;
            _hand.isTracking = tracked;
            if (!tracked) return;

            Transform3D Joint(XRHandTracker.HandJoint joint)
            {
                var transform = tracker.GetHandJointTransform(joint);
                return new Transform3D(transform.Basis.Orthonormalized() * JointAdjustment, transform.Origin);
            }
            var wrist = Joint(XRHandTracker.HandJoint.Wrist);
            if (!wrist.IsFinite())
            {
                _hand.isTracking = false;
                return;
            }
            var original = wrist;
            if (steam) wrist = CorrectWrist(wrist, Joint(XRHandTracker.HandJoint.MiddleFingerMetacarpal).Origin, Joint(XRHandTracker.HandJoint.PinkyFingerMetacarpal).Origin);
            (_hand.wristPosition, _hand.wristRotation) = Convert(wrist);
            if (steam && !_wristChecked && _state is { isTracking: true } && _profile.EndsWith("index_controller")) CheckWrist(original, wrist);
            var toWrist = wrist.AffineInverse();
            //both lists have thumb to little finger, from the wrist to the tip, the thumb without an intermediate segment
            for (var i = 0; i < Segments; i++)
            {
                var segment = toWrist * Joint(XRHandTracker.HandJoint.ThumbMetacarpal + i);
                if (segment.IsFinite()) (_hand.segmentPositions[i], _hand.segmentRotations[i]) = Convert(segment);
            }
        }
    }
}
