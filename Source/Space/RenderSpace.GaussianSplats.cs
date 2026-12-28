using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace
{
    private void HandleGaussianSplatsUpdate(GaussianSplatRenderablesUpdate update)
    {
        GaussianSplats.HandleAdditionRemoval(update);
        if (update.states.IsEmpty) return;
        foreach (var state in SharedMemoryAccessor.Instance.AccessData(update.states))
        {
            if (state.renderableIndex < 0) break;
            GaussianSplats[state.renderableIndex].UpdateState(state);
        }
    }
}
