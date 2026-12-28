using System.Collections.Generic;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source.Cameras;

/// <summary>
/// The user's settings for shadows (QualityConfig)
/// </summary>
//TODO: perPixelLights and skinWeightMode
public static class RenderQuality
{
    private static float _distance = 175f;
    private static ShadowCascadeMode _cascades = ShadowCascadeMode.FourCascades;
    private static ShadowResolutionMode? _resolution;
    private static volatile QualityConfig _new;

    /// <summary>
    /// Can be called on any thread
    /// </summary>
    public static void Handle(QualityConfig config) =>
        _new = new QualityConfig { shadowCascades = config.shadowCascades, shadowResolution = config.shadowResolution, shadowDistance = config.shadowDistance };

    /// <summary>
    /// Call this for every directional light. Without a distance godot spreads the shadow over everything the camera sees
    /// </summary>
    public static void ApplyToDirectional(Rid light)
    {
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowMaxDistance, _distance);
        RenderingServer.LightDirectionalSetShadowMode(light, _cascades switch
        {
            ShadowCascadeMode.None => RenderingServer.LightDirectionalShadowMode.Orthogonal,
            ShadowCascadeMode.TwoCascades => RenderingServer.LightDirectionalShadowMode.Parallel2Splits,
            _ => RenderingServer.LightDirectionalShadowMode.Parallel4Splits,
        });
        //unity's defaults
        float[] splits = _cascades is ShadowCascadeMode.TwoCascades ? [1f / 3f, 1f, 1f] : [0.067f, 0.2f, 0.467f];
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowSplit1Offset, splits[0]);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowSplit2Offset, splits[1]);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowSplit3Offset, splits[2]);
    }

    /// <summary>
    /// Call this once per frame, on the main thread
    /// </summary>
    public static void Update(ICollection<RenderSpace> spaces)
    {
        if (_new is not { } config) return;
        _new = null;
        if (config.shadowDistance > 0f) _distance = config.shadowDistance;
        _cascades = config.shadowCascades;
        if (_resolution != config.shadowResolution)
        {
            _resolution = config.shadowResolution;
            RenderingServer.DirectionalShadowAtlasSetSize(config.shadowResolution switch
            {
                ShadowResolutionMode.Low => 512, ShadowResolutionMode.Medium => 1024, ShadowResolutionMode.High => 2048, _ => 4096,
            }, false);
        }
        foreach (var space in spaces)
            foreach (var light in space.Lights)
                if (light.Type is RenderingServer.LightType.Directional) ApplyToDirectional(light.LightRid);
    }
}
