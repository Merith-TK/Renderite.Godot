using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public class MaterialInstance
{
    public Rid MaterialRid = RenderingServer.MaterialCreate();
    
    public MaterialRenderType Type
    {
        get;
        set
        {
            field = value;
            UpdateBlendMode();
        }
    } = MaterialRenderType.Opaque;
    public float SourceBlendProp
    {
        get;
        set
        {
            field = value;
            UpdateBlendMode();
        }
    }
    public float DestinationBlendProp
    {
        get;
        set
        {
            field = value;
            UpdateBlendMode();
        }
    }
    public bool UseBlendMode;

    /// <summary>
    /// As sent by the host, RenderPriority is what's left of it in godot
    /// </summary>
    public int RenderQueue
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ShaderChanged?.Invoke(this);
        }
    } = -1;
    /// <summary>
    /// Set when a renderer with a sorting order uses this. unity sorts by that first, but godot by priority, so there
    /// can't be one. MeshInstance uses the queue to sort the layers of a mesh instead
    /// </summary>
    public bool IgnorePriority
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdatePassPriorities();
        }
    }
    public int RenderPriority
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdatePassPriorities();
        }
    }
    private void UpdateBlendMode()
    {
        //format: MaterialRenderType, SrcBlendProp, DstBlendProp
        //Opaque = Opaque, 1, 0
        //Cutout = TransparentCutout, 1, 0
        //Alpha = Transparent, 5, 10
        //Transparent = Transparent, 1, 10
        //Additive = Transparent, 1, 1
        //Multiply = Transparent, 2, 0
        if (!UseBlendMode) return;
        //for some reason, resonite still uses unity's frankly shit blending system, so we have to convert it here
        ShaderVariant variant;
        switch (Type)
        {
            //unity blends with whatever factors are set, the render type doesn't matter for that
            case MaterialRenderType.Opaque when Mathf.IsZeroApprox(DestinationBlendProp) && !Mathf.IsEqualApprox(SourceBlendProp, 2):
                variant = ShaderVariant.BlendModeOpaque;
                break;
            case MaterialRenderType.TransparentCutout:
                variant = ShaderVariant.BlendModeCutout;
                break;
            case MaterialRenderType.Transparent:
            default:
            {
                if (Mathf.IsEqualApprox(SourceBlendProp, 1))
                    variant = DestinationBlendProp switch
                    {
                        0 => ShaderVariant.BlendModeOpaque,
                        10 => ShaderVariant.BlendModeTransparent,
                        _ => ShaderVariant.BlendModeAdditive,
                    };
                else if (Mathf.IsEqualApprox(SourceBlendProp, 5))
                    variant = ShaderVariant.BlendModeAlpha;
                else
                    variant = ShaderVariant.BlendModeMultiply;
                break;
            }
        }
        if ((Variant & ShaderVariant.BlendModeMask) == variant) return;
        //GD.Print($"Changing blend mode: {variant}");
        ChangeBaseShader(variant, ShaderVariant.BlendModeMask);
    }

    //unity stencil state, see UpdateStencil
    public int StencilRef
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdateStencil();
        }
    }
    public int StencilComp
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdateStencil();
        }
    } = 8; //Always
    public int StencilOp
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            UpdateStencil();
        }
    }
    public int ColorMask
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            ChangeBaseShader(value == 0 ? ShaderVariant.ColorMaskNone : 0, ShaderVariant.ColorMaskNone);
        }
    } = 15;

    /// <summary>
    /// Converts unity's stencil state to godot's stencil_mode. Godot's stencil_mode only supports a single reference value
    /// that's used for both comparison and writing, always replaces on write, and has no read/write masks, so:
    /// - Keep doesn't write, Replace writes the reference
    /// - Increment/Decrement write ref +/- 1. If compared with Equal (the usual "push/pop mask" pattern), the comparison is
    ///   shifted so it still passes where the buffer equals the original ref (it also passes for values beyond it)
    /// - Zero writes 0 (comparison is against 0 too), Invert is ignored
    /// - Read/write masks are ignored
    /// </summary>
    private void UpdateStencil()
    {
        //unity CompareFunction: 0 Disabled, 1 Never, 2 Less, 3 Equal, 4 LessEqual, 5 Greater, 6 NotEqual, 7 GreaterEqual, 8 Always
        //unity StencilOp: 0 Keep, 1 Zero, 2 Replace, 3 IncrSat, 4 DecrSat, 5 Invert, 6 IncrWrap, 7 DecrWrap
        var reference = Mathf.Clamp(StencilRef, 0, 255);
        StencilCompare? compare = StencilComp switch
        {
            2 => StencilCompare.Less,
            3 => StencilCompare.Equal,
            4 => StencilCompare.LessOrEqual,
            5 => StencilCompare.Greater,
            6 => StencilCompare.NotEqual,
            7 => StencilCompare.GreaterOrEqual,
            8 => StencilCompare.Always,
            _ => null, //disabled, never isn't supported
        };
        var write = false;
        if (compare.HasValue)
        {
            switch (StencilOp)
            {
                case 1:
                    write = true;
                    reference = 0;
                    break;
                case 2:
                    write = true;
                    break;
                case 3:
                case 6:
                    write = true;
                    if (compare == StencilCompare.Equal) compare = StencilCompare.Greater; //ref + 1 > buffer, buffer <= ref
                    reference = StencilOp == 3 ? Mathf.Min(reference + 1, 255) : (reference + 1) & 255;
                    break;
                case 4:
                case 7:
                    write = true;
                    if (compare == StencilCompare.Equal) compare = StencilCompare.Less; //ref - 1 < buffer, buffer >= ref
                    reference = StencilOp == 4 ? Mathf.Max(reference - 1, 0) : (reference - 1) & 255;
                    break;
            }
            //always without a write does nothing
            if (compare == StencilCompare.Always && !write) compare = null;
        }

        ShaderVariant variant = 0;
        if (compare.HasValue)
        {
            variant |= (ShaderVariant)(((int)compare.Value + 1) << ShaderVariantBits.StencilCompareShift);
            variant |= (ShaderVariant)(reference << ShaderVariantBits.StencilRefShift);
            if (write) variant |= ShaderVariant.StencilWrite;
        }
        ChangeBaseShader(variant, ShaderVariant.StencilMask);
    }

    public void SetValue(StringName name, Variant value) => SetParam(name, value);

    /// <summary>
    /// Sets a shader parameter on every pass, and remembers it for passes created later
    /// </summary>
    private void SetParam(StringName name, Variant value)
    {
        _params[name] = value;
        var converted = ConvertColor(name, value);
        foreach (var material in AllMaterials) RenderingServer.MaterialSetParam(material, name, converted);
    }

    /// <summary>
    /// The host sends colors sRGB encoded. unity decodes them when the shader declares the property as Color, ports mark those
    /// uniforms as source_color. godot only does the same for Color values, vectors are always passed as they are
    /// </summary>
    private Variant ConvertColor(StringName name, Variant value)
    {
        if (value.VariantType is not global::Godot.Variant.Type.Vector4 || !(Shader?.ColorUniforms.Contains(name) ?? false)) return value;
        var v = value.AsVector4();
        return new Color(v.X, v.Y, v.Z, v.W);
    }
    public void SetTexture(int id, TextureEntry entry)
    {
        var name = MaterialManager.PropertyIdMap[id];
        var str = name.ToString();
        var rid = entry?.Rid ?? new Rid();
        SetParam($"{str}_Nearest", rid);
        SetParam($"{str}_Linear", rid);
        SetParam($"{str}_Anisotropic", rid);
        SetParam($"{str}_Flags", entry is not null ? ((int)entry.Flags) : 0);

        if (_textureCache.TryGetValue(id, out var existing) && existing is not null) existing.FlagsChanged -= EntryOnFlagsChanged;
        _textureCache[id] = entry;
        if (entry is not null) entry.FlagsChanged += EntryOnFlagsChanged;
    }
    private void EntryOnFlagsChanged(TextureEntry obj)
    {
        var ids = _textureCache.Where(i => i.Value == obj).Select(i => i.Key);
        foreach (var id in ids)
        {
            var name = MaterialManager.PropertyIdMap[id];
            var str = name.ToString();
            SetParam($"{str}_Flags", (int)obj.Flags);
        }
    }

    public ShaderInstance Shader
    {
        get;
        set
        {
            if (field == value) return;
            var old = field;
            field = value;
            UseBlendMode = false;
            SetShaderRid(field?.GetShader(Variant) ?? new Rid());
            old?.Return(Variant); //after the materials stopped using it
            //the new shader can declare different properties as colors
            foreach (var (name, param) in _params)
            {
                if (param.VariantType is not global::Godot.Variant.Type.Vector4) continue;
                var converted = ConvertColor(name, param);
                foreach (var material in AllMaterials) RenderingServer.MaterialSetParam(material, name, converted);
            }
            UpdatePasses();
            //_paramCache.Clear();
            foreach (var entry in _textureCache.Where(i => i.Value is not null)) entry.Value.FlagsChanged -= EntryOnFlagsChanged;
            _textureCache.Clear();
            ShaderChanged?.Invoke(this);
        }
    }
    /// <summary>
    /// Raised when the shader or render queue changes, so mesh renderers can switch meshes if MeshVariant changed and sort
    /// their layers again
    /// </summary>
    public event Action<MaterialInstance> ShaderChanged;
    public MeshVariant MeshVariant => Shader?.MeshVariant ?? MeshVariant.Default;
    public bool Instantiated;
    
    public ShaderVariant Variant;

    //public Dictionary<int, Variant> _paramCache = new();
    public Dictionary<int, TextureEntry> _textureCache = new();

    /*
    private Rid _currentShader;
    private void ChangeShader(Rid shaderRid)
    {
        if (MaterialRid == new Rid()) return;
        if (shaderRid == new Rid() || _currentShader == new Rid())
        {
            RenderingServer.MaterialSetShader(MaterialRid, shaderRid);
            _currentShader = shaderRid;
            return;
        }
        var list = RenderingServer.GetShaderParameterList(_currentShader).Select(i => i["name"].AsStringName()).Select(i => (i, RenderingServer.MaterialGetParam(MaterialRid, i))).ToArray();
        RenderingServer.MaterialSetShader(MaterialRid, shaderRid);
        foreach (var param in list) RenderingServer.MaterialSetParam(MaterialRid, param.Item1, param.Item2);
        _currentShader = shaderRid;
    }
    */

    public void ChangeBaseShader(ShaderVariant value, ShaderVariant mask)
    {
        var oldVariant = Variant;
        var newVariant = (Variant & (~mask)) | (value & mask);
        if (oldVariant == newVariant) return;
        //GD.Print($"Changing shader variant. Old: {oldVariant:X} New: {newVariant:X}");
        Variant = newVariant;
        if (Shader is null) return;
        SetShaderRid(Shader.GetShader(Variant));
        Shader.Return(oldVariant);
    }

    //extra passes of multi pass shaders (ShaderInstance.PassValues), chained after MaterialRid with next_pass
    private Rid[] _passMaterials = [];
    private Rid _shaderRid;
    private readonly Dictionary<StringName, Variant> _params = new();
    public IReadOnlyDictionary<StringName, Variant> Parameters => _params;
    /// <summary>
    /// Packed ids of the assigned textures by property, including ones that don't exist (yet)
    /// </summary>
    public readonly Dictionary<int, int> TextureIds = new();

    private IEnumerable<Rid> AllMaterials => _passMaterials.Prepend(MaterialRid);

    private void SetShaderRid(Rid shader)
    {
        _shaderRid = shader;
        foreach (var material in AllMaterials) RenderingServer.MaterialSetShader(material, shader);
    }

    /// <summary>
    /// Unity draws passes in order. godot sorts surfaces with the same depth and priority arbitrarily, so each pass needs its own
    /// </summary>
    private void UpdatePassPriorities()
    {
        var passes = AllMaterials.ToArray();
        var first = Mathf.Min(IgnorePriority ? 0 : RenderPriority, 128 - passes.Length);
        for (var i = 0; i < passes.Length; i++) RenderingServer.MaterialSetRenderPriority(passes[i], first + i);
    }

    /// <summary>
    /// Creates or frees the extra pass materials for the current shader, and sets each pass' uniform
    /// </summary>
    private void UpdatePasses()
    {
        var values = Shader?.PassValues ?? [];
        var extraCount = Mathf.Max(values.Length - 1, 0);
        if (_passMaterials.Length != extraCount)
        {
            foreach (var material in _passMaterials) RenderingServer.FreeRid(material);
            _passMaterials = new Rid[extraCount];
            for (var i = 0; i < extraCount; i++)
            {
                var material = RenderingServer.MaterialCreate();
                RenderingServer.MaterialSetShader(material, _shaderRid);
                foreach (var (name, value) in _params) RenderingServer.MaterialSetParam(material, name, ConvertColor(name, value));
                _passMaterials[i] = material;
            }
            var chain = AllMaterials.ToArray();
            for (var i = 0; i < chain.Length; i++)
                RenderingServer.MaterialSetNextPass(chain[i], i + 1 < chain.Length ? chain[i + 1] : new Rid());
            UpdatePassPriorities();
        }
        if (values.Length == 0) return;
        var passes = AllMaterials.ToArray();
        for (var i = 0; i < passes.Length; i++) RenderingServer.MaterialSetParam(passes[i], Shader.PassUniform, values[i]);
    }

    //TODO: apparently frooxengine just doesn't remove materials? uhhhhhhh?
    private void Cleanup()
    {
        foreach (var material in _passMaterials) RenderingServer.FreeRid(material);
        _passMaterials = [];
        RenderingServer.FreeRid(MaterialRid);
        //_paramCache.Clear();
        foreach (var entry in _textureCache) entry.Value.FlagsChanged -= EntryOnFlagsChanged;
        _textureCache.Clear();
    }
}
