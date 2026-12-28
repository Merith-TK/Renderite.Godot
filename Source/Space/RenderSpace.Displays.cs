using Renderite.Godot.Source.Cameras;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace
{
    private SceneInstanceList<BlitToDisplayInstance> _displays;

    private void HandleDisplaysUpdate(BlitToDisplayRenderablesUpdate data)
    {
        if (data is null) return;
        _displays ??= new SceneInstanceList<BlitToDisplayInstance>(this);
        _displays.HandleAdditionRemoval(data);
        if (data.states.IsEmpty) return;
        foreach (var state in SharedMemoryAccessor.Instance.AccessData(data.states))
        {
            if (state.renderableIndex < 0) break;
            _displays[state.renderableIndex].UpdateState(state);
        }
    }
}
