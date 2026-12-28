using Renderite.Godot.Source.Splats;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Shows a GaussianSplatAsset, see SplatDrawing
/// </summary>
public class GaussianSplatInstance : SceneInstance
{
    public GaussianSplatRendererState State { get; private set; }
    public GaussianSplatAsset Asset { get; private set; }

    public void UpdateState(GaussianSplatRendererState state)
    {
        State = state;
        Asset = RendererManager.Instance.AssetManager.GetGaussianSplat(state.gaussianSplatAssetId);
    }

    //it isn't an object in godot's scene
    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }

    public override void Cleanup()
    {
        Asset = null;
        base.Cleanup();
    }
}
