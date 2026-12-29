using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Shared;

namespace Renderite.Godot.Source.Cameras;

/// <summary>
/// Shows a texture on top of the whole window (display 0), or full screen on another monitor
/// </summary>
public class BlitToDisplayInstance : SceneInstance
{
    private static readonly StringName FlipUName = "flip_u";
    private static readonly StringName FlipVName = "flip_v";
    private static readonly StringName IsLinearName = "is_linear";
    private static readonly StringName PictureName = "picture";

    private const string ShaderCode = """
        shader_type canvas_item;
        render_mode unshaded;
        uniform sampler2D picture : filter_linear;
        uniform bool flip_u;
        uniform bool flip_v;
        uniform bool is_linear;
        void fragment() {
            COLOR = textureLod(picture, mix(UV, 1.0 - UV, vec2(ivec2(int(flip_u), int(flip_v)))), 0.0);
            if (is_linear) COLOR.rgb = mix(COLOR.rgb * 12.92, 1.055 * pow(max(COLOR.rgb, 0.0), vec3(1.0 / 2.4)) - 0.055, step(vec3(0.0031308), COLOR.rgb));
        }
        """;
    private static readonly List<BlitToDisplayInstance> All = [];
    private static Rid _shader;

    private BlitToDisplayState _state;
    private Node _parent;
    private CanvasLayer _layer;
    private Rid _background;
    private Rid _item;
    private Rid _material;
    private (Vector2 size, Vector2 texture, Color background)? _drawn;

    protected override void OnInitialize() => All.Add(this);
    public void UpdateState(BlitToDisplayState state)
    {
        _state = state;
        InstanceValid = true;
    }

    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void UpdateAll()
    {
        foreach (var item in All) item.Update();
    }
    private void Update()
    {
        var texture = InstanceValid && Base.IsVisibleInTree() ? RendererManager.Instance.AssetManager.TextureManager.Get(_state.textureId) : null;
        var parent = texture is null ? null : GetParent(_state.displayIndex);
        if (_parent != parent)
        {
            Clear();
            if (parent is not null) Create(parent);
            _parent = parent;
        }
        if (parent is null) return;

        var size = _layer.GetViewport().GetVisibleRect().Size;
        var textureSize = new Vector2(Mathf.Max(texture.Width, 1), Mathf.Max(texture.Height, 1));
        //render textures are the right way up here, all others start at the bottom
        RenderingServer.MaterialSetParam(_material, FlipUName, _state.flipHorizontally != texture.Flags.HasFlag(TextureFlags.FlipU));
        RenderingServer.MaterialSetParam(_material, FlipVName, _state.flipVertically == texture.Flags.HasFlag(TextureFlags.FlipV));
        RenderingServer.MaterialSetParam(_material, IsLinearName, texture is RenderTextureEntry || (texture.Flags & TextureFlags.Profile) is TextureFlags.ProfileLinear);
        RenderingServer.MaterialSetParam(_material, PictureName, texture.Rid);
        //unity uses the sRGB value as if it was linear
        var background = _state.backgroundColor.ToGodotColor().LinearToSrgb() with { A = 1f };
        if (_drawn == (size, textureSize, background)) return;
        _drawn = (size, textureSize, background);
        RenderingServer.CanvasItemClear(_background);
        RenderingServer.CanvasItemAddRect(_background, new Rect2(Vector2.Zero, size), background);
        RenderingServer.CanvasItemClear(_item);
        RenderingServer.CanvasItemAddRect(_item, GetRect(size, textureSize), Colors.White);
    }
    /// <summary>
    /// Unity's renderer computes it like this, which isn't quite the right aspect ratio for wide textures
    /// </summary>
    private static Rect2 GetRect(Vector2 size, Vector2 texture)
    {
        var display = size / Mathf.Max(size.X, size.Y);
        var picture = texture / Mathf.Max(texture.X, texture.Y);
        if (picture.X > display.X || display.Y > picture.Y)
        {
            var space = display.Y - picture.Y * display.X / picture.X;
            return new Rect2(0f, space * 0.5f * size.Y, size.X, (1f - space) * size.Y);
        }
        else
        {
            var space = display.X - picture.X * display.Y / picture.Y;
            return new Rect2(space * 0.5f * size.X, 0f, (1f - space) * size.X, size.Y);
        }
    }

    private void Create(Node parent)
    {
        _layer = new CanvasLayer { Layer = 100 };
        parent.AddChild(_layer);
        if (!_shader.IsValid)
        {
            _shader = RenderingServer.ShaderCreate();
            RenderingServer.ShaderSetCode(_shader, ShaderCode);
        }
        _material = RenderingServer.MaterialCreate();
        RenderingServer.MaterialSetShader(_material, _shader);
        _background = RenderingServer.CanvasItemCreate();
        _item = RenderingServer.CanvasItemCreate();
        RenderingServer.CanvasItemSetParent(_background, _layer.GetCanvas());
        RenderingServer.CanvasItemSetParent(_item, _layer.GetCanvas());
        RenderingServer.CanvasItemSetDrawIndex(_item, 1);
        RenderingServer.CanvasItemSetMaterial(_item, _material);
    }
    private void Clear()
    {
        if (_layer is null) return;
        RenderingServer.FreeRid(_item);
        RenderingServer.FreeRid(_background);
        RenderingServer.FreeRid(_material);
        _layer.QueueFree();
        _layer = null;
        _parent = null;
        _drawn = null;
        FreeUnusedWindows();
    }

    //windows on other monitors
    private static readonly Dictionary<int, Window> Windows = new();
    private static Node GetParent(int display)
    {
        if (display <= 0) return display == 0 ? Main.Instance : null;
        if (Windows.TryGetValue(display, out var window)) return window;
        var primary = DisplayServer.GetPrimaryScreen();
        var screens = Enumerable.Range(0, DisplayServer.GetScreenCount()).Where(i => i != primary).ToArray();
        if (display > screens.Length) return null;
        Main.Instance.GetTree().Root.GuiEmbedSubwindows = false;
        var screen = screens[display - 1];
        window = new Window
        {
            Title = "Renderite", Borderless = true, Unfocusable = true, InitialPosition = Window.WindowInitialPosition.Absolute,
            Position = DisplayServer.ScreenGetPosition(screen), Size = DisplayServer.ScreenGetSize(screen), Disable3D = true,
        };
        Main.Instance.AddChild(window);
        return Windows[display] = window;
    }
    private static void FreeUnusedWindows()
    {
        foreach (var (display, window) in Windows)
        {
            if (All.Any(i => i._parent == window)) continue;
            Windows.Remove(display);
            window.QueueFree();
        }
    }

    //the canvas shows it, not an instance
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        All.Remove(this);
        Clear();
        base.Cleanup();
    }
}
