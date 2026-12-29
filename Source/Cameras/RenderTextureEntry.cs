using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Cameras;
using Renderite.Shared;

namespace Renderite.Godot.Source;

/// <summary>
/// How a camera draws to its render texture
/// </summary>
/// <param name="Transparent">Whether it has no sky</param>
/// <param name="Rect">The part of the texture it draws to, from 0 to 1 and with y from the top</param>
/// <param name="Depth">Cameras with a higher one draw later</param>
/// <param name="Keeps">Whether it draws over what's already in the texture</param>
/// <param name="Background">Its color if it's half transparent</param>
/// <param name="Shadows">Whether spot and point lights have shadows</param>
/// <param name="Smooth">Whether it has antialiasing</param>
public record struct CameraTarget(bool Transparent, Rect2 Rect, float Depth = 0f, bool Keeps = false, Vector4 Background = default, bool Shadows = false, bool Smooth = false)
{
    public static readonly Rect2 All = new(0f, 0f, 1f, 1f);
    /// <summary>
    /// Whether nothing of what was in the texture before can be seen
    /// </summary>
    public bool Overwrites => !Keeps && Rect == All;
    public bool IsSimple => Overwrites && Background == default;
}

/// <summary>
/// A texture that cameras draw to (CameraInstance, CameraPortalInstance). Nearly always there's one, which fills it, and it draws directly.
/// Otherwise each camera has a viewport, and a canvas puts their pictures together
/// </summary>
public class RenderTextureEntry : TextureEntry
{
    private static readonly StringName PictureName = "picture";
    private static readonly StringName BackgroundName = "background";

    private const int ShadowAtlasSize = 2048;
    private const string LayerShader = """
        shader_type canvas_item;
        render_mode unshaded, BLENDING;
        uniform sampler2D picture : filter_nearest;
        uniform vec4 background;
        void fragment() {
            COLOR = textureLod(picture, UV, 0.0);
            COLOR = vec4(COLOR.rgb + background.rgb * (1.0 - COLOR.a), max(COLOR.a, background.a));
        }
        """;
    private static readonly Rid[] LayerShaders = new Rid[2];

    private sealed class Attached
    {
        public Rid Camera;
        public bool Enabled;
        public CameraTarget Target;
        //only if it's one of several layers
        public Rid Viewport;
        public Rid Item;
        public Rid Material;
        public Vector2I Size;
    }

    private readonly Rid _viewport = RenderingServer.ViewportCreate();
    private readonly List<Attached> _cameras = [];
    private Rid _direct;
    /// <summary>
    /// Whether the alpha of its pixels means something. Shaders see 1 otherwise, but the data on the graphics card has others
    /// </summary>
    public bool HasAlpha { get; private set; }
    private Rid _canvas;

    public RenderTextureEntry()
    {
        SetUp(_viewport);
        RenderingServer.ViewportSetSize(_viewport, 4, 4);
        Rid = RenderingServer.ViewportGetTexture(_viewport);
    }
    private static void SetUp(Rid viewport)
    {
        RenderingServer.ViewportSetUpdateMode(viewport, RenderingServer.ViewportUpdateMode.Disabled);
        RenderingServer.ViewportSetUseHdr2D(viewport, true); //keeps the colors linear, unity uses half floats too
        RenderingServer.ViewportSetActive(viewport, true);
    }

    public void SetSize(int width, int height)
    {
        Width = Mathf.Clamp(width, 4, 8192);
        Height = Mathf.Clamp(height, 4, 8192);
        RenderingServer.ViewportSetSize(_viewport, Width, Height);
        if (_canvas.IsValid) Update();
        else if (!_direct.IsValid) Clear();
        RightEye?.SetSize(width, height);
    }

    /// <summary>
    /// The graphics card doesn't clear the memory of a new texture, and it can take a while until a camera draws to it
    /// </summary>
    private void Clear()
    {
        RenderingServer.ViewportSetDisable3D(_viewport, true);
        RenderingServer.ViewportSetTransparentBackground(_viewport, true);
        RenderingServer.ViewportSetClearMode(_viewport, RenderingServer.ViewportClearMode.Always);
        RenderingServer.ViewportSetUpdateMode(_viewport, RenderingServer.ViewportUpdateMode.Once);
    }

    /// <summary>
    /// What the right eye sees in a mirror. Unity draws both eyes side by side to the same texture. Null until it's needed
    /// </summary>
    public RenderTextureEntry RightEye { get; private set; }
    public RenderTextureEntry GetRightEye()
    {
        if (RightEye is not null) return RightEye;
        var entry = new RenderTextureEntry();
        entry.SetSize(Width, Height);
        return RightEye = entry;
    }
    public void SetStereo(bool stereo)
    {
        var flags = stereo ? Flags | TextureFlags.RightEye : Flags & ~TextureFlags.RightEye;
        if (flags == Flags) return;
        Flags = flags;
        InvokeFlagsChanged();
    }

    /// <summary>
    /// The viewport a camera draws to. What it needs has to be drawn before that
    /// </summary>
    public Rid GetViewport(Rid camera) => _cameras.Find(i => i.Camera == camera) is { Viewport.IsValid: true } layer ? layer.Viewport : _viewport;
    public Vector2I GetSize(Rid camera) => _cameras.Find(i => i.Camera == camera) is { Viewport.IsValid: true } layer ? layer.Size : new Vector2I(Width, Height);

    public void Attach(Rid camera, bool enabled, CameraTarget target)
    {
        var item = _cameras.Find(i => i.Camera == camera);
        if (item is null) _cameras.Add(item = new Attached { Camera = camera });
        else if (item.Enabled == enabled && item.Target == target) return;
        item.Enabled = enabled;
        item.Target = target;
        Update();
    }
    public void Detach(Rid camera)
    {
        if (_cameras.Find(i => i.Camera == camera) is not { } item) return;
        ClearLayer(item);
        _cameras.Remove(item);
        Update();
    }
    /// <summary>
    /// Whether a camera that's attached already draws
    /// </summary>
    public void SetEnabled(Rid camera, bool enabled)
    {
        if (_cameras.Find(i => i.Camera == camera) is not { } item || item.Enabled == enabled) return;
        item.Enabled = enabled;
        Update();
    }

    private bool _freed;
    private void Update()
    {
        if (_freed) return; //cameras can outlive their texture
        var drawing = _cameras.Where(i => i.Enabled).OrderBy(i => i.Target.Depth).ToList();
        var first = drawing.FindLastIndex(i => i.Target.Overwrites);
        if (first > 0) drawing.RemoveRange(0, first);

        if (drawing.Count == 0)
        {
            RenderingServer.ViewportSetUpdateMode(_viewport, RenderingServer.ViewportUpdateMode.Disabled);
            RenderingServer.ViewportAttachCamera(_viewport, _direct = new Rid());
            ClearLayers();
            return;
        }
        //makes it draw before the window, which would show the last frame otherwise
        RenderingServer.ViewportSetParentViewport(_viewport, Main.Instance.GetViewport().GetViewportRid());
        if (drawing is [{ Target.IsSimple: true } only])
        {
            ClearLayers();
            HasAlpha = only.Target.Transparent;
            RenderingServer.ViewportSetDisable3D(_viewport, false);
            RenderingServer.ViewportSetClearMode(_viewport, RenderingServer.ViewportClearMode.Always);
            Connect(_viewport, only);
            if (_direct != only.Camera) RenderingServer.ViewportAttachCamera(_viewport, _direct = only.Camera);
            RenderingServer.ViewportSetUpdateMode(_viewport, RenderingServer.ViewportUpdateMode.Always);
            return;
        }

        HasAlpha = true;
        if (!_canvas.IsValid)
        {
            _canvas = RenderingServer.CanvasCreate();
            RenderingServer.ViewportAttachCanvas(_viewport, _canvas);
            RenderingServer.ViewportAttachCamera(_viewport, _direct = new Rid());
            RenderingServer.ViewportSetDisable3D(_viewport, true);
            RenderingServer.ViewportSetTransparentBackground(_viewport, true);
            RenderingServer.ViewportSetPositionalShadowAtlasSize(_viewport, 0);
            RenderingServer.ViewportSetScreenSpaceAA(_viewport, RenderingServer.ViewportScreenSpaceAA.Disabled);
        }
        //without one that fills it, the old picture stays in the rest
        RenderingServer.ViewportSetClearMode(_viewport, drawing[0].Target.Overwrites ? RenderingServer.ViewportClearMode.Always : RenderingServer.ViewportClearMode.OnlyNextFrame);
        foreach (var item in _cameras)
            if (!drawing.Contains(item)) ClearLayer(item);
        for (var i = 0; i < drawing.Count; i++)
        {
            var item = drawing[i];
            if (!item.Viewport.IsValid)
            {
                item.Viewport = RenderingServer.ViewportCreate();
                SetUp(item.Viewport);
                RenderingServer.ViewportSetParentViewport(item.Viewport, _viewport);
                RenderingServer.ViewportAttachCamera(item.Viewport, item.Camera);
                RenderingServer.ViewportSetUpdateMode(item.Viewport, RenderingServer.ViewportUpdateMode.Always);
                item.Material = RenderingServer.MaterialCreate();
                RenderingServer.MaterialSetParam(item.Material, PictureName, RenderingServer.ViewportGetTexture(item.Viewport));
                item.Item = RenderingServer.CanvasItemCreate();
                RenderingServer.CanvasItemSetParent(item.Item, _canvas);
                RenderingServer.CanvasItemSetMaterial(item.Item, item.Material);
            }
            var texture = new Vector2(Width, Height);
            var rect = new Rect2((item.Target.Rect.Position * texture).Round(), (item.Target.Rect.Size * texture).Round().Max(Vector2.One));
            item.Size = (Vector2I)rect.Size;
            RenderingServer.ViewportSetSize(item.Viewport, item.Size.X, item.Size.Y);
            Connect(item.Viewport, item);
            RenderingServer.MaterialSetShader(item.Material, GetLayerShader(item.Target.Keeps));
            RenderingServer.MaterialSetParam(item.Material, BackgroundName, item.Target.Background);
            RenderingServer.CanvasItemClear(item.Item);
            RenderingServer.CanvasItemAddRect(item.Item, rect, Colors.White);
            RenderingServer.CanvasItemSetDrawIndex(item.Item, i);
        }
        RenderingServer.ViewportSetUpdateMode(_viewport, RenderingServer.ViewportUpdateMode.Always);
    }
    private static void Connect(Rid viewport, Attached item)
    {
        RenderingServer.ViewportSetScenario(viewport, Main.Scenario);
        RenderingServer.ViewportSetTransparentBackground(viewport, item.Target.Transparent);
        RenderingServer.ViewportSetScreenSpaceAA(viewport, item.Target.Smooth ? RenderingServer.ViewportScreenSpaceAA.Smaa : RenderingServer.ViewportScreenSpaceAA.Disabled);
        SetShadows(viewport, item.Target.Shadows);
    }
    private static Rid GetLayerShader(bool blends)
    {
        ref var shader = ref LayerShaders[blends ? 1 : 0];
        if (shader.IsValid) return shader;
        shader = RenderingServer.ShaderCreate();
        RenderingServer.ShaderSetCode(shader, LayerShader.Replace("BLENDING", blends ? "blend_premul_alpha" : "blend_disabled"));
        return shader;
    }

    private void ClearLayers()
    {
        if (!_canvas.IsValid) return;
        foreach (var item in _cameras) ClearLayer(item);
        RenderingServer.FreeRid(_canvas);
        _canvas = new Rid();
    }
    private static void ClearLayer(Attached item)
    {
        if (!item.Viewport.IsValid) return;
        RenderingServer.FreeRid(item.Item);
        RenderingServer.FreeRid(item.Material);
        RenderingServer.FreeRid(item.Viewport);
        item.Item = item.Material = item.Viewport = new Rid();
    }

    /// <summary>
    /// Whether spot and point lights have shadows. Off by default
    /// </summary>
    public static void SetShadows(Rid viewport, bool enabled)
    {
        RenderingServer.ViewportSetPositionalShadowAtlasSize(viewport, enabled ? ShadowAtlasSize : 0);
        //the same parts as in godot's own viewports
        int[] parts = [4, 4, 16, 64];
        for (var i = 0; i < parts.Length; i++) RenderingServer.ViewportSetPositionalShadowAtlasQuadrantSubdivision(viewport, i, parts[i]);
    }

    public void SetFlipU(bool flip)
    {
        var flags = flip ? Flags | TextureFlags.FlipU : Flags & ~TextureFlags.FlipU;
        if (flags == Flags) return;
        Flags = flags;
        InvokeFlagsChanged();
    }

    public void Free()
    {
        RightEye?.Free();
        ClearLayers();
        _freed = true;
        RenderingServer.FreeRid(_viewport);
    }
}
