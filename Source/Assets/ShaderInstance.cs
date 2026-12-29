using System;
using System.Collections.Generic;
using System.Text;
using Godot;

namespace Renderite.Godot.Source;

public enum ShaderVariant
{
    BlendModeMask = 0b00000000_00000000_00000000_00000111,

    BlendModeNone = 0,
    BlendModeOpaque,
    BlendModeCutout,
    BlendModeAlpha,
    BlendModeTransparent,
    BlendModeAdditive,
    BlendModeMultiply,

    CullModeMask  = 0b00000000_00000000_00000000_00011000,

    CullModeFront = 0b00000000_00000000_00000000_00001000,
    CullModeBack  = 0b00000000_00000000_00000000_00010000,
    CullModeOff   = 0b00000000_00000000_00000000_00011000,

    ZTestMask = 0b00000000_00000000_00000000_01100000,
    ZTestDefault = 0,
    ZTestInvert = 0b00000000_00000000_00000000_00100000,
    ZTestDisable = 0b00000000_00000000_00000000_01000000,

    ZWriteMask = 0b00000000_00000000_00000001_10000000,
    ZWriteOn = 0b00000000_00000000_00000000_10000000,
    ZWriteOff = 0b00000000_00000000_00000001_00000000,
}

// One uploaded shader (one ShaderUpload asset) and every compiled
// Godot variant of it materials have asked for. A variant is the
// blend/cull/ztest/zwrite bitfield plus the feature defines
// inferred from a material's property stream (see
// MaterialKeywordInference.cs and MATERIALS.md). Materials sharing
// the same variant+defines share one compiled shader; Return()
// drops it when the last user leaves.
public class ShaderInstance
{
    private class InternalShader
    {
        public Rid Rid => Shader.GetRid();
        public readonly Shader Shader = new();
        public int Users;
    }
    private readonly Dictionary<string, InternalShader> _shaderMap = new();
    public string BaseShader;

    // Library shader name in use (e.g. "Unlit"), the host shader's
    // original name before family approximation (e.g.
    // "overlayunlit"), and keywords the host/mod actually supplied.
    // MaterialInstance uses these to infer feature defines without
    // redefining anything already in BaseShader.
    public string Name;
    public string OriginalName;
    public HashSet<string> HostKeywords = new();

    private static string Key(ShaderVariant variant, string definesKey) =>
        $"{(int)variant}|{definesKey ?? ""}";

    public void Return(ShaderVariant variant, string definesKey)
    {
        var key = Key(variant, definesKey);
        if (!_shaderMap.TryGetValue(key, out var value)) return;
        value.Users--;
        if (value.Users <= 0) _shaderMap.Remove(key);
    }
    public Rid GetShader(ShaderVariant variant, string[] defines)
    {
        var definesKey = defines is null ? "" : string.Join(",", defines);
        var key = Key(variant, definesKey);
        if (!_shaderMap.TryGetValue(key, out var value))
        {
            value = new InternalShader();
            var code = new StringBuilder();

            //blend mode variant
            var blend = variant & ShaderVariant.BlendModeMask;
            if (blend > 0) code.Append($"#define BLEND_MODE {((int)blend) - 1}\n");

            //cull mode variant
            var cull = variant & ShaderVariant.CullModeMask;
            if (cull > 0)
            {
                switch (cull)
                {
                    case ShaderVariant.CullModeOff:
                        code.Append("#define CULL_MODE 0\n");
                        break;
                    case ShaderVariant.CullModeFront:
                        code.Append("#define CULL_MODE 1\n");
                        break;
                    case ShaderVariant.CullModeBack:
                        code.Append("#define CULL_MODE 2\n");
                        break;
                }
            }

            //depth test variant
            var depth = variant & ShaderVariant.ZTestMask;
            if (depth > 0) code.Append(depth is ShaderVariant.ZTestInvert ? "#define ZTEST_MODE 1\n" : "#define ZTEST_MODE 2\n");

            var zwrite = variant & ShaderVariant.ZWriteMask;
            if (zwrite > 0) code.Append(zwrite is ShaderVariant.ZWriteOn ? "#define ZWRITE_MODE 0\n" : "#define ZWRITE_MODE 1\n");

            //feature defines inferred from the material's property
            //stream; host-supplied keywords are already prepended to
            //BaseShader by MaterialManager, so skip duplicates.
            if (defines is not null)
                foreach (var define in defines)
                    if (!HostKeywords.Contains(define))
                        code.Append($"#define {define}\n");

            code.Append(BaseShader);
            value.Shader.Code = code.ToString();
            _shaderMap[key] = value;
        }
        value.Users++;
        return value.Rid;
    }
}
