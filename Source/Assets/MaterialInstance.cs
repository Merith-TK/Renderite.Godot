using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source;

// One host material: a RenderingServer material RID plus everything
// needed to rebuild its shader when state changes.
//
// Keyword inference (2026-12-28, see MATERIALS.md): the ported
// shaders gate texture/color/map sampling behind Unity keywords
// the patches mod used to supply. Unpatched, no keywords arrive,
// so Unlit rendered flat white regardless of its texture. This
// class now tracks which properties the host has set (the same
// presence signal resolite uses on material records) and asks
// MaterialKeywordInference for feature defines; when the inferred
// set changes, the material is rebound to a shader variant with
// those defines and every cached parameter is reapplied.
public class MaterialInstance
{
    public Rid MaterialRid = RenderingServer.MaterialCreate();

    // Fired whenever params, textures, shader, variant or inferred
    // defines change. Override materials (property blocks) and the
    // skybox applier subscribe so they can refresh in place.
    public event System.Action Changed = () => { };
    public string[] Defines => _defines;
    public System.Collections.Generic.IReadOnlyDictionary<StringName, Variant> ParamCache => _paramCache;

    public MaterialRenderType Type
    {
        get;
        set
        {
            field = value;
            _blendConfigured = true;
            UpdateBlendMode();
            RefreshInferredDefines();
        }
    } = MaterialRenderType.Opaque;
    public float SourceBlendProp
    {
        get;
        set
        {
            field = value;
            _blendConfigured = true;
            UpdateBlendMode();
        }
    }
    public float DestinationBlendProp
    {
        get;
        set
        {
            field = value;
            _blendConfigured = true;
            UpdateBlendMode();
        }
    }
    public bool UseBlendMode;
    private bool _blendConfigured;

    public int RenderPriority
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            RenderingServer.MaterialSetRenderPriority(MaterialRid, value);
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
            case MaterialRenderType.Opaque:
                variant = ShaderVariant.BlendModeOpaque;
                break;
            case MaterialRenderType.TransparentCutout:
                variant = ShaderVariant.BlendModeCutout;
                break;
            case MaterialRenderType.Transparent:
            default:
            {
                if (Mathf.IsEqualApprox(SourceBlendProp, 1))
                    variant = Mathf.IsEqualApprox(DestinationBlendProp, 10) ? ShaderVariant.BlendModeTransparent : ShaderVariant.BlendModeAdditive;
                else if (Mathf.IsEqualApprox(SourceBlendProp, 5))
                    variant = ShaderVariant.BlendModeAlpha;
                else
                    variant = ShaderVariant.BlendModeMultiply;
                break;
            }
        }
        if ((Variant & ShaderVariant.BlendModeMask) == variant) return;
        ChangeBaseShader(variant, ShaderVariant.BlendModeMask);
    }

    // Every parameter the host has set, by name, so a shader rebind
    // (variant change, inferred-define change, shader change) can
    // reapply them all. Godot 4.7.2 keeps material params across
    // material_set_shader (verified in a scratch project), so this
    // is belt-and-braces, not the fix itself.
    private readonly Dictionary<StringName, Variant> _paramCache = new();
    // Property names the host has set, for keyword inference.
    private readonly HashSet<string> _valuesPresent = new();
    private readonly HashSet<string> _texturesPresent = new();
    private bool _outline;
    private string[] _defines = System.Array.Empty<string>();
    private string _definesKey = "";

    public void SetValue(StringName name, Variant value)
    {
        _paramCache[name] = value;
        RenderingServer.MaterialSetParam(MaterialRid, name, value);
        var str = name.ToString();
        _valuesPresent.Add(str);
        // Text outline is a value-driven feature, not presence:
        // outline size or a non-transparent outline color turns it on.
        if (str == "_OutlineSize" && value.VariantType == global::Godot.Variant.Type.Float && value.AsSingle() > 0f)
            _outline = true;
        if (str == "_OutlineColor" && value.VariantType == global::Godot.Variant.Type.Vector4 && value.AsVector4().W > 0f)
            _outline = true;
        RefreshInferredDefines();
        Changed.Invoke();
    }

    public void SetTexture(int id, TextureEntry entry)
    {
        ApplyTexture(id, entry);
        var name = MaterialManager.PropertyIdMap[id].ToString();
        if (entry is not null) _texturesPresent.Add(name);
        else _texturesPresent.Remove(name);

        if (_textureCache.TryGetValue(id, out var existing) && existing is not null) existing.FlagsChanged -= EntryOnFlagsChanged;
        _textureCache[id] = entry;
        if (entry is not null) entry.FlagsChanged += EntryOnFlagsChanged;
        RefreshInferredDefines();
        Changed.Invoke();
    }
    private void ApplyTexture(int id, TextureEntry entry) =>
        ApplyTextureTo(MaterialRid, id, entry);

    public static void ApplyTextureTo(Rid materialRid, int id, TextureEntry entry)
    {
        var str = MaterialManager.PropertyIdMap[id].ToString();
        var rid = entry?.Rid ?? new Rid();
        RenderingServer.MaterialSetParam(materialRid, $"{str}_Nearest", rid);
        RenderingServer.MaterialSetParam(materialRid, $"{str}_Linear", rid);
        RenderingServer.MaterialSetParam(materialRid, $"{str}_Anisotropic", rid);
        RenderingServer.MaterialSetParam(materialRid, $"{str}_Flags", entry is not null ? ((int)entry.Flags) : 0);
    }

    // Materialize this material onto another RID (property-block
    // override), with extra feature defines the block implies
    // (e.g. RECTCLIP when the block carries _Rect). Caller applies
    // block params afterwards so they win.
    // Returns the defines key used, so the caller can Return() the
    // previous shader variant reference instead of leaking a user
    // count on every refresh.
    public string ApplyTo(Rid targetRid, string[] extraDefines)
    {
        var defines = extraDefines is { Length: > 0 }
            ? _defines.Concat(extraDefines).Distinct().OrderBy(d => d, System.StringComparer.Ordinal).ToArray()
            : _defines;
        if (Shader is not null)
            RenderingServer.MaterialSetShader(targetRid, Shader.GetShader(Variant, defines));
        foreach (var (name, value) in _paramCache)
            RenderingServer.MaterialSetParam(targetRid, name, value);
        foreach (var (id, entry) in _textureCache)
            ApplyTextureTo(targetRid, id, entry);
        return string.Join(",", defines);
    }
    private void EntryOnFlagsChanged(TextureEntry obj)
    {
        var ids = _textureCache.Where(i => i.Value == obj).Select(i => i.Key);
        foreach (var id in ids)
        {
            var str = MaterialManager.PropertyIdMap[id].ToString();
            RenderingServer.MaterialSetParam(MaterialRid, $"{str}_Flags", (int)obj.Flags);
        }
    }

    // Recompute inferred defines from property presence; rebind the
    // shader only when the set actually changed, so a steady stream
    // of property updates costs one set comparison each.
    private void RefreshInferredDefines()
    {
        if (Shader is null) return;
        var defines = MaterialKeywordInference.Infer(
            Shader.Name, Shader.OriginalName,
            _texturesPresent, _valuesPresent,
            Type == MaterialRenderType.TransparentCutout, _outline);
        var key = string.Join(",", defines);
        if (key == _definesKey) return;
        Shader.Return(Variant, _definesKey);
        _defines = defines;
        _definesKey = key;
        RenderingServer.MaterialSetShader(MaterialRid, Shader.GetShader(Variant, _defines));
        ReapplyParams();
    }

    private void ReapplyParams()
    {
        foreach (var (name, value) in _paramCache)
            RenderingServer.MaterialSetParam(MaterialRid, name, value);
        foreach (var (id, entry) in _textureCache)
            ApplyTexture(id, entry);
    }

    public ShaderInstance Shader
    {
        get;
        set
        {
            if (field == value) return;
            field?.Return(Variant, _definesKey);
            field = value;
            // Blend state belongs to the material, not the shader:
            // keep it across a shader change instead of silently
            // reverting to opaque until the host resends it.
            UseBlendMode = _blendConfigured;
            _defines = System.Array.Empty<string>();
            _definesKey = "";
            RenderingServer.MaterialSetShader(MaterialRid,
                field?.GetShader(Variant, _defines) ?? new Rid());
            // Textures and params stay cached across the change;
            // the old code cleared the texture cache here, which
            // dropped flag updates and any texture the host did
            // not resend after SetShader.
            ReapplyParams();
            UpdateBlendMode();
            RefreshInferredDefines();
            Changed.Invoke();
        }
    }
    public bool Instantiated;

    public ShaderVariant Variant;

    public Dictionary<int, TextureEntry> _textureCache = new();

    public void ChangeBaseShader(ShaderVariant value, ShaderVariant mask)
    {
        var oldVariant = Variant;
        var newVariant = (Variant & (~mask)) | (value & mask);
        if (oldVariant == newVariant) return;
        Variant = newVariant;
        if (Shader is null) { Changed.Invoke(); return; }
        RenderingServer.MaterialSetShader(MaterialRid, Shader.GetShader(Variant, _defines));
        Shader.Return(oldVariant, _definesKey);
        ReapplyParams();
        Changed.Invoke();
    }

    //TODO: apparently frooxengine just doesn't remove materials? uhhhhhhh?
    private void Cleanup()
    {
        RenderingServer.FreeRid(MaterialRid);
        foreach (var entry in _textureCache) entry.Value.FlagsChanged -= EntryOnFlagsChanged;
        _textureCache.Clear();
    }
}
