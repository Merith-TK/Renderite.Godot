using Godot;

namespace Renderite.Godot.Source;

/// <summary>
/// Puts the active render space's skybox material (RenderSpaceUpdate.skyboxMaterialAssetId) on the WorldEnvironment's sky.
/// Only materials with a sky shader (shader_type sky, e.g. ProceduralSkybox, GradientSkybox) can be used, anything else
/// (or no skybox) falls back to the scene's default sky material
/// </summary>
public static class SkyboxManager
{
    private static Rid _sky;
    private static Rid _defaultMaterial;
    private static bool _initialized;
    private static Rid _currentMaterial;
    private static int _warnedMaterial = int.MinValue;

    private static bool Initialize()
    {
        if (_initialized) return true;
        var environment = Main.Instance?.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")?.Environment;
        if (environment?.Sky is null) return false;
        _sky = environment.Sky.GetRid();
        _defaultMaterial = environment.Sky.SkyMaterial?.GetRid() ?? new Rid();
        _currentMaterial = _defaultMaterial;
        _initialized = true;
        return true;
    }

    /// <summary>
    /// Only for closing: the sky must not use a material that's freed
    /// </summary>
    public static void Reset()
    {
        if (_initialized) RenderingServer.SkySetMaterial(_sky, _defaultMaterial);
        _initialized = false;
    }

    public static void Apply(int materialAssetId)
    {
        if (!Initialize()) return;

        var material = _defaultMaterial;
        if (materialAssetId >= 0 &&
            RendererManager.Instance.AssetManager.MaterialManager.Materials.TryGetValue(materialAssetId, out var instance))
        {
            //the shader can still change, so this is checked every frame
            if (instance.Shader?.BaseShader?.Contains("shader_type sky") ?? false) material = instance.MaterialRid;
            else if (instance.Shader?.BaseShader is not null && _warnedMaterial != materialAssetId)
            {
                _warnedMaterial = materialAssetId;
                GD.Print($"Skybox material {materialAssetId} doesn't use a sky shader, using the default sky");
            }
        }

        if (material == _currentMaterial) return;
        _currentMaterial = material;
        RenderingServer.SkySetMaterial(_sky, material);
    }
}
