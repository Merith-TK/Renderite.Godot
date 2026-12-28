using System;
using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source.Vr;

/// <summary>
/// Lets tools/qa.py test VR without a headset and without an OpenXR runtime: godot's own interface for phones draws both eyes next to
/// each other in the window, with the same shaders as for a real headset. The controllers and hands are made up here.
/// It can't tell whether real poses, buttons and vibrations are right
/// </summary>
public partial class FakeHeadset : Node
{
    public const string Argument = "--qa-stereo";
    public static FakeHeadset Instance { get; private set; }

    private readonly Dictionary<string, XRControllerTracker> _controllers = new();

    /// <param name="kind">Name of the controllers in OpenXR's profiles, such as index_controller</param>
    public FakeHeadset(string kind)
    {
        Instance = this;
        var headset = XRServer.FindInterface("Native mobile") as MobileVRInterface ?? throw new InvalidOperationException("godot has no interface for phones");
        //no distortion of the lenses, so the pictures can be compared
        headset.K1 = headset.K2 = 0.0;
        headset.EyeHeight = 1.7;
        if (!headset.Initialize()) throw new InvalidOperationException("the interface for phones doesn't start");
        XRServer.PrimaryInterface = headset;

        foreach (var left in (bool[])[true, false])
        {
            var name = left ? "left_hand" : "right_hand";
            var controller = new XRControllerTracker { Name = name, Type = XRServer.TrackerType.Controller, Profile = "/interaction_profiles/valve/" + kind,
                Hand = left ? XRPositionalTracker.TrackerHand.Left : XRPositionalTracker.TrackerHand.Right };
            XRServer.AddTracker(controller);
            _controllers[name] = controller;
            MoveController(name, new Vector3(left ? -0.25f : 0.25f, 1.45f, -0.5f), Vector3.Zero);
        }
        AddHand();
    }
    public FakeHeadset()
    {
    }

    /// <param name="degrees">Pitch, yaw, roll of the direction the controller points at</param>
    public void MoveController(string name, Vector3 position, Vector3 degrees)
    {
        var aim = new Transform3D(Basis.FromEuler(degrees * (Mathf.Pi / 180f)), position);
        foreach (var pose in (string[])["aim", "default"]) _controllers[name].SetPose(pose, aim, Vector3.Zero, Vector3.Zero, XRPose.TrackingConfidenceEnum.High);
    }

    public void SetInput(string name, string action, string value) =>
        _controllers[name].SetInput(action, bool.TryParse(value, out var pressed) ? pressed : value.ToFloat());

    /// <summary>
    /// A flat left hand, palm down, a bit above its controller
    /// </summary>
    private static void AddHand()
    {
        const XRHandTracker.HandJointFlags valid = XRHandTracker.HandJointFlags.PositionValid | XRHandTracker.HandJointFlags.PositionTracked
            | XRHandTracker.HandJointFlags.OrientationValid | XRHandTracker.HandJointFlags.OrientationTracked;
        var hand = new XRHandTracker { Name = "/user/hand_tracker/left", Hand = XRPositionalTracker.TrackerHand.Left, HasTrackingData = true };
        //godot's rotation of the joints, see VrInput
        var adjustment = new Basis(new Quaternion(0f, -Mathf.Sqrt(0.5f), Mathf.Sqrt(0.5f), 0f));
        var origin = new Vector3(-0.3f, 1.6f, -0.45f);
        void Set(int joint, float x, float forward, float yaw = 0f)
        {
            hand.SetHandJointTransform((XRHandTracker.HandJoint)joint, new Transform3D(new Basis(Vector3.Up, yaw) * adjustment, origin + new Vector3(x, 0f, -forward)));
            hand.SetHandJointFlags((XRHandTracker.HandJoint)joint, valid);
        }

        Set((int)XRHandTracker.HandJoint.Palm, 0f, 0.05f);
        Set((int)XRHandTracker.HandJoint.Wrist, 0f, 0f);
        for (var i = 0; i < 4; i++) Set((int)XRHandTracker.HandJoint.ThumbMetacarpal + i, 0.025f + i * 0.02f, 0.02f + i * 0.025f, -0.7f);
        float[] lengths = [0.03f, 0.09f, 0.13f, 0.155f, 0.175f];
        for (var finger = 0; finger < 4; finger++)
            for (var i = 0; i < 5; i++)
                Set((int)XRHandTracker.HandJoint.IndexFingerMetacarpal + finger * 5 + i, 0.02f - finger * 0.018f, lengths[i]);
        XRServer.AddTracker(hand);
    }
}
