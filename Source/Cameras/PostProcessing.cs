using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Scene;
using Environment = Godot.Environment;

namespace Renderite.Godot.Source.Cameras;

/// <summary>
/// The effects unity adds to cameras with post processing: bloom here, antialiasing on the viewport
/// </summary>
//TODO: ambient occlusion, screen space reflections, motion blur
public static class PostProcessing
{
    //how much of the picture is added to it again, for blurs that get twice as wide each time. measured from pictures of unity's renderer
    //that are 800 pixels wide. it has no threshold
    private static readonly float[] BloomLevels = [0.010f, 0.016f, 0.003f];
    private const int GodotLevels = 7;
    private static readonly Dictionary<int, Environment> Skies = new();

    /// <summary>
    /// The environment for a camera that draws the sky. The others change their own with SetBloom
    /// </summary>
    public static Rid GetSky(Vector2I size)
    {
        var shift = GetShift(size);
        if (Skies.TryGetValue(shift, out var environment)) return environment.GetRid();
        environment = CameraInstance.CreateEnvironment();
        environment.BackgroundMode = Environment.BGMode.Sky;
        SetBloom(environment, size);
        Skies[shift] = environment;
        return environment.GetRid();
    }

    /// <summary>
    /// Bloom gets larger with the picture
    /// </summary>
    private static int GetShift(Vector2I size) => Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(Mathf.Max(size.X, size.Y) / 800f) / Mathf.Log(2f)), 0, GodotLevels - BloomLevels.Length);
    public static void SetBloom(Environment environment, Vector2I size)
    {
        var shift = GetShift(size);
        environment.GlowEnabled = true;
        environment.GlowNormalized = false;
        environment.GlowIntensity = 1f;
        environment.GlowStrength = 1f;
        environment.GlowBloom = 1f;
        environment.GlowBlendMode = Environment.GlowBlendModeEnum.Additive;
        for (var i = 0; i < GodotLevels; i++) environment.SetGlowLevel(i, i >= shift && i - shift < BloomLevels.Length ? BloomLevels[i - shift] : 0f);
    }
}
