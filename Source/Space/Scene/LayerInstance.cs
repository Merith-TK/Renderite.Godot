using Godot;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Puts a node and its children on a layer (see TransformNode.Layer)
/// </summary>
public class LayerInstance : SceneInstance
{
    public LayerType? Type { get; private set; }

    public void SetLayer(LayerType type)
    {
        Type = type;
        Base.ForcedLayer = type;
    }

    public override void Cleanup()
    {
        if (GodotObject.IsInstanceValid(Base)) Base.ForcedLayer = null;
        Type = null;
        base.Cleanup();
    }
}
