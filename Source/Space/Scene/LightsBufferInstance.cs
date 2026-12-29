using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Lights of a particle system. The host sends them for this renderer directly, there's no asset in between
/// </summary>
public class LightsBufferInstance : AssetSceneInstance
{
    private readonly List<(Rid light, Rid instance)> _lights = [];
    private int? _id;
    private LightsBufferRendererState _state;

    private readonly object _lock = new();
    private LightData[] _submitted = [];
    private int _count;
    private bool _changed;

    public void UpdateState(LightsBufferRendererState state)
    {
        if (_id is null)
        {
            _id = state.globalUniqueId;
            RendererManager.Instance.AssetManager.RenderBuffers.Lights[state.globalUniqueId] = this;
        }
        if (state.lightType != _state.lightType) Resize(0);
        _state = state;
        InstanceValid = true;
        foreach (var (light, _) in _lights) LightInstance.SetShadow(light, state.shadowType, state.shadowStrength, state.shadowBias, state.shadowNormalBias);
        lock (_lock) UpdateLights();
    }

    /// <summary>
    /// Called on the messaging thread
    /// </summary>
    public void Submit(LightsBufferRendererSubmission submission)
    {
        var lights = submission.lights.IsEmpty || submission.lightsCount <= 0 ? default : SharedMemoryAccessor.Instance.AccessData(submission.lights)[..submission.lightsCount];
        lock (_lock)
        {
            if (_submitted.Length < lights.Length) _submitted = new LightData[lights.Length];
            lights.CopyTo(_submitted);
            _count = lights.Length;
            _changed = true;
        }
    }
    public void ApplySubmission()
    {
        lock (_lock)
        {
            if (!_changed) return;
            _changed = false;
            UpdateLights();
        }
    }

    private void Resize(int count)
    {
        while (_lights.Count > count)
        {
            var (light, instance) = _lights[^1];
            _lights.RemoveAt(_lights.Count - 1);
            RenderingServer.FreeRid(instance);
            RenderingServer.FreeRid(light);
        }
        while (_lights.Count < count)
        {
            var light = LightInstance.Create(_state.lightType.ToGodot());
            var instance = RenderingServer.InstanceCreate2(light, Main.Scenario);
            RenderingServer.InstanceSetLayerMask(instance, uint.MaxValue); //see LightInstance
            RenderingServer.InstanceSetVisible(instance, Base.IsVisibleInTree());
            LightInstance.SetShadow(light, _state.shadowType, _state.shadowStrength, _state.shadowBias, _state.shadowNormalBias);
            _lights.Add((light, instance));
        }
    }

    private void UpdateLights()
    {
        if (!InstanceValid) return;
        Resize(_count);
        var node = Base.GlobalTransform;
        var scale = (node.Basis.Column0.Length() + node.Basis.Column1.Length() + node.Basis.Column2.Length()) / 3f;
        var type = _state.lightType.ToGodot();
        for (var i = 0; i < _count; i++)
        {
            ref var data = ref _submitted[i];
            var (light, instance) = _lights[i];
            var color = new Color(Limit(data.color.x, 64f), Limit(data.color.y, 64f), Limit(data.color.z, 64f));
            LightInstance.SetColor(light, type, color, Limit(data.intensity, 1024f), Limit(data.range * scale, 1e6f), Mathf.Clamp(Limit(data.angle, 180f), 0f, 180f));
            RenderingServer.InstanceSetTransform(instance, LightTransform(node, data));
        }
    }
    private static Transform3D LightTransform(Transform3D node, in LightData data)
    {
        var rotation = data.orientation.ToGodot();
        rotation = rotation.LengthSquared() > 1e-6f ? rotation.Normalized() : Quaternion.Identity;
        var position = data.point.ToGodot();
        var transform = node * new Transform3D(new Basis(rotation), position.IsFinite() ? position : Vector3.Zero);
        //unity's lights shine forward and godot's backward
        transform.Basis = (Mathf.Abs(transform.Basis.Determinant()) > 1e-20f ? transform.Basis.Orthonormalized() : Basis.Identity) * new Basis(Vector3.Right, Mathf.Pi);
        return transform;
    }
    private static float Limit(float value, float limit) => float.IsFinite(value) ? Mathf.Clamp(value, -limit, limit) : 0f;

    protected override void UpdateTransform()
    {
        lock (_lock) UpdateLights();
    }
    protected override void OnVisibilityChanged()
    {
        foreach (var (_, instance) in _lights) RenderingServer.InstanceSetVisible(instance, Base.IsVisibleInTree());
    }

    public override void Cleanup()
    {
        if (_id is { } id) RendererManager.Instance.AssetManager.RenderBuffers.Lights.TryRemove(new KeyValuePair<int, LightsBufferInstance>(id, this));
        Resize(0);
        base.Cleanup();
    }
}
