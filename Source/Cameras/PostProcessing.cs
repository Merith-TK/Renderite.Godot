using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Scene;
using Renderite.Shared;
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
    /// <summary>
    /// Godot only calculates levels above 0.01, but adds all above 0.0001. The ones between would show whatever was in the graphics
    /// memory, so the levels are larger and GlowIntensity makes up for it
    /// </summary>
    private const float LevelScale = 100f;
    /// <summary>
    /// The bloom intensity in the settings that gives the same strength as above
    /// </summary>
    private const float DefaultIntensity = 1f;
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
    public static void SetBloom(Environment environment, Vector2I size, float intensity = DefaultIntensity)
    {
        var strength = GetStrength(intensity) / GetStrength(DefaultIntensity);
        var shift = GetShift(size);
        environment.GlowEnabled = true;
        environment.GlowNormalized = false;
        environment.GlowIntensity = strength / LevelScale;
        environment.GlowStrength = 1f;
        environment.GlowBloom = 1f;
        environment.GlowBlendMode = Environment.GlowBlendModeEnum.Additive;
        for (var i = 0; i < GodotLevels; i++) environment.SetGlowLevel(i, i >= shift && i - shift < BloomLevels.Length ? BloomLevels[i - shift] * LevelScale : 0f);
    }
    private static float GetStrength(float intensity) => Mathf.Pow(2f, intensity / 10f) - 1f;

    //the main view, with the user's settings
    private static volatile PostProcessingConfig _new;
    private static PostProcessingConfig _config;
    private static Environment _environment;
    private static (Vector2I size, float bloom, AntiAliasingMethod antialiasing)? _applied;

    /// <summary>
    /// Can be called on any thread
    /// </summary>
    public static void Handle(PostProcessingConfig config) => _new = new PostProcessingConfig { bloomIntensity = config.bloomIntensity, antialiasing = config.antialiasing };

    /// <summary>
    /// Call this once per frame, on the main thread
    /// </summary>
    /// <param name="vrActive">Nothing is added in VR</param>
    //TODO: VR
    public static void UpdateMain(Camera3D camera, ICollection<RenderSpace> spaces, bool vrActive)
    {
        if (_new is { } config)
        {
            _new = null;
            _config = config;
        }
        if (_config is null) return;
        //unity draws the dash with another camera without effects. here they would make its text blurry
        var isOff = vrActive || spaces.Any(i => i.IsActive && i.Meshes.Any(IsOverlay));
        var size = (Vector2I)camera.GetViewport().GetVisibleRect().Size;
        var state = (size, isOff ? 0f : _config.bloomIntensity, isOff ? AntiAliasingMethod.Off : _config.antialiasing);
        if (_applied == state) return;
        _applied = state;

        if (state.Item2 > 0f)
        {
            if (_environment is null)
            {
                _environment = CameraInstance.CreateEnvironment();
                _environment.BackgroundMode = Environment.BGMode.Sky;
            }
            SetBloom(_environment, size, state.Item2);
            camera.Environment = _environment;
        }
        else camera.Environment = null;
        RenderingServer.ViewportSetScreenSpaceAA(camera.GetViewport().GetViewportRid(), state.Item3 switch
        {
            AntiAliasingMethod.Off => RenderingServer.ViewportScreenSpaceAA.Disabled,
            AntiAliasingMethod.FXAA => RenderingServer.ViewportScreenSpaceAA.Fxaa,
            _ => RenderingServer.ViewportScreenSpaceAA.Smaa, //TAA needs motion vectors, which not all shaders have here
        });
    }
    private static bool IsOverlay(MeshInstance mesh) =>
        mesh.InstanceValid && (mesh.Base.LayerMask & TransformNode.OverlayMask) != 0 && mesh.Materials.Any(i => i is not null) && mesh.Base.IsVisibleInTree();
}
