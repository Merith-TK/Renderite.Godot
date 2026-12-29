// SkyboxManager: applies the host skybox material to Godot's sky.
// The host signals sky as a material asset id on the active
// non-overlay space; Unity assigns it to RenderSettings.skybox.
// Godot sky materials must be sky shaders, so known params are
// copied into ResoniteSky instead. RendererManager orchestrates.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using Godot;

namespace Renderite.Godot.Source;

public class SkyboxManager
{
    private readonly WorldEnvironment _worldEnvironment;
    private readonly Func<int, MaterialInstance> _materialLookup;
    private ShaderMaterial _skyMaterial;
    private MaterialInstance _skySource;
    private Rid _skyClaimedRdRid;
    private Texture2Drd _skyPanoramaTex;
    private string _skyLoggedParams;

    public SkyboxManager(WorldEnvironment worldEnvironment,
        Func<int, MaterialInstance> materialLookup)
    {
        _worldEnvironment = worldEnvironment;
        _materialLookup = materialLookup;
    }

    public void Apply(int spaceId, int skyboxMaterialAssetId)
    {
        if (_worldEnvironment is null) return;
        var material = skyboxMaterialAssetId >= 0
            ? _materialLookup(skyboxMaterialAssetId) : null;
        if (material == _skySource)
        {
            // Re-check every frame, not only until first claim:
            // texture data uploads replace the underlying
            // RenderingDevice texture (TextureReplace on a stable
            // RS RID), freeing the RD RID the sky claimed, and
            // upload does not fire the material's Changed event.
            // RefreshSkyParams re-claims only when the RD RID
            // differs, so steady-state cost is one RID lookup.
            if (_skySource is not null) RefreshSkyParams();
            return;
        }
        _skyClaimedRdRid = new Rid();
        _skyPanoramaTex = null;
        _skyLoggedParams = null;
        if (_skySource is not null) _skySource.Changed -= RefreshSkyParams;
        _skySource = material;
        if (_skySource is not null) _skySource.Changed += RefreshSkyParams;

        _worldEnvironment.Environment ??= new global::Godot.Environment();
        var env = _worldEnvironment.Environment;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky ??= new Sky();
        _skyMaterial ??= new ShaderMaterial
        {
            Shader = ResourceLoader.Load<Shader>("res://Resources/Shaders/ResoniteSky.gdshader"),
        };
        env.Sky.SkyMaterial = _skyMaterial;
        DebugLog.Print($"[Skybox] space={spaceId} materialAsset={skyboxMaterialAssetId} " +
            $"shader={(material?.Shader?.Identity.OriginalName is { Length: > 0 } orig ? orig : material?.Shader?.Identity.Name ?? "none")}");
        RefreshSkyParams();
    }

    // Only these host params mean anything to ResoniteSky; copying
    // the whole param cache let unrelated values land on same-named
    // sky uniforms.
    private static readonly string[] SkyParamNames =
        ["_Color", "_SkyTint", "_GroundColor", "_Exposure"];

    private void RefreshSkyParams()
    {
        if (_skyMaterial is null) return;
        var summary = new System.Text.StringBuilder();
        TextureEntry panoramaEntry = null;
        if (_skySource is not null)
        {
            foreach (var name in SkyParamNames)
            {
                if (!_skySource.ParamCache.TryGetValue(name, out var value)) continue;
                _skyMaterial.SetShaderParameter(name, value);
                summary.Append($"{name}={value} ");
            }
            foreach (var (id, entry) in _skySource._textureCache)
            {
                if (entry is null) continue;
                var propName = MaterialManager.PropertyIdMap[id].ToString();
                if (propName is not ("_MainTex" or "_Tex")) continue;
                summary.Append($"{propName}={entry.Width}x{entry.Height}/{entry.Format} " +
                               $"instantiated={entry.Instantiated} ");
                // Prefer _MainTex when both are present so the
                // claimed entry cannot flip-flop between frames.
                if (panoramaEntry is null || propName == "_MainTex")
                    panoramaEntry = entry;
            }
        }
        // entry.Rid is a RenderingServer texture RID; Texture2Drd
        // wants a RenderingDevice RID. Wrapping the RS RID directly
        // is an invalid RD texture and renders magenta (verified in
        // a scratch project). Convert, and re-claim whenever the
        // converted RID changes: uploads TextureReplace the RS RID,
        // freeing the RD RID claimed earlier. When no valid
        // panorama exists the gradient fallback renders, never
        // magenta.
        var rdRid = panoramaEntry is { Instantiated: true } && panoramaEntry.Rid.IsValid
            ? RenderingServer.TextureGetRdTexture(panoramaEntry.Rid)
            : new Rid();
        var hasPanorama = rdRid.IsValid;
        if (hasPanorama && rdRid != _skyClaimedRdRid)
        {
            _skyClaimedRdRid = rdRid;
            _skyPanoramaTex = new Texture2Drd { TextureRdRid = rdRid };
            _skyMaterial.SetShaderParameter("_PanoramaTex", _skyPanoramaTex);
            summary.Append("reclaimed ");
        }
        if (!hasPanorama)
        {
            _skyClaimedRdRid = new Rid();
            _skyPanoramaTex = null;
        }
        _skyMaterial.SetShaderParameter("_HasPanorama", hasPanorama ? 1f : 0f);
        if (DebugLog.Enabled)
        {
            var line = summary.ToString();
            if (line != _skyLoggedParams)
            {
                _skyLoggedParams = line;
                DebugLog.Print($"[Skybox] params: {(line.Length > 0 ? line : "(none)")}panorama={hasPanorama}");
            }
        }
    }
}
