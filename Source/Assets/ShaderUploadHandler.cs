// ShaderUploadHandler: ShaderUpload/Unload commands. Resolves
// identity (ShaderIdentityResolver), loads the library .gdshader,
// prepends host keywords as #defines, caches by raw file value.
// Written by Lantern (AI) at Zach's direction; docs/no-mod-rendering.md.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public class ShaderUploadHandler
{
    public readonly Dictionary<string, ShaderInstance> Shaders = new();
    public readonly Dictionary<int, ShaderInstance> ShaderMap = new();
    private bool _libraryConfigured;
    private bool _missingNativeLogged;

    // The library is whatever .gdshader files ship in
    // Resources/Shaders/; enumeration replaces a hardcoded list.
    private void EnsureLibrary()
    {
        if (_libraryConfigured) return;
        _libraryConfigured = true;
        var stems = new List<string>();
        using var dir = DirAccess.Open("res://Resources/Shaders");
        if (dir != null)
            foreach (var file in dir.GetFiles())
                if (file.EndsWith(".gdshader"))
                    stems.Add(file[..^".gdshader".Length]);
        if (stems.Count == 0)
            GD.PrintErr("[ShaderUpload] could not enumerate res://Resources/Shaders; " +
                        "every shader will fall back to magenta");
        ShaderIdentityResolver.ConfigureLibrary(stems);
    }

    public void Handle(ShaderUpload command)
    {
        EnsureLibrary();
        var cacheKey = command.file ?? "";
        if (Shaders.TryGetValue(cacheKey, out var cached))
            ShaderMap[command.assetId] = cached;
        else
        {
            var identity = ShaderIdentityResolver.Resolve(command.file);
            var shader = new ShaderInstance { Identity = identity };
            var path = $"res://Resources/Shaders/{identity.Name}.gdshader";
            if (!identity.IsFallback && ResourceLoader.Exists(path))
            {
                var baseCode = new StringBuilder();
                foreach (var keyword in identity.Keywords)
                    baseCode.Append($"#define {keyword}\n");
                baseCode.Append(ResourceLoader.Load<Shader>(path).Code);
                shader.BaseShader = baseCode.ToString();
            }
            else
            {
                // Loud, always: magenta must never be silent.
                if (!NativeShaderIdentity.LibraryAvailable && !_missingNativeLogged)
                {
                    _missingNativeLogged = true;
                    GD.PrintErr("[ShaderUpload] native shader-identity library not found; " +
                                "build it with native/shader-identity/build.ps1 (or build.sh) " +
                                "so bundle paths can resolve without the patches mod");
                }
                GD.PrintErr($"[ShaderUpload] magenta fallback for " +
                            $"'{(identity.OriginalName.Length > 0 ? identity.OriginalName : command.file)}'" +
                            $"{(identity.Variant.Length > 0 ? $" variant {identity.Variant}" : "")}: {identity.Detail}");
                var fallback = ResourceLoader.Load<Shader>(
                    "res://Resources/Shaders/Fallback.gdshader");
                shader.BaseShader = fallback?.Code
                    ?? "shader_type spatial;\nvoid fragment() { ALBEDO = vec3(1.0, 0.0, 1.0); }";
            }
            DebugLog.Print($"[ShaderUpload] file='{command.file}' -> {identity.Name} " +
                $"via {identity.Source} keywords=[{string.Join(" ", identity.Keywords)}]" +
                $"{(identity.Variant.Length > 0 ? $" variant={identity.Variant}" : "")} " +
                $"({identity.Detail})");
            Shaders[cacheKey] = shader;
            ShaderMap[command.assetId] = shader;
        }

        RendererManager.Instance.BackgroundMessagingManager.SendCommand(
            new ShaderUploadResult { assetId = command.assetId, instanceChanged = true });
    }

    public void Handle(ShaderUnload command) => ShaderMap.Remove(command.assetId);
}
