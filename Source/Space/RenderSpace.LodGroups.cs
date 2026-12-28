using System.Linq;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace
{
    private void HandleLodGroupsUpdate(LODGroupRenderablesUpdate update)
    {
        LodGroups.HandleAdditionRemoval(update);
        if (update.states.IsEmpty) return;
        var levels = update.lodStates.IsEmpty ? [] : SharedMemoryAccessor.Instance.AccessData(update.lodStates);
        var ids = update.packedMeshRendererIds.IsEmpty ? [] : SharedMemoryAccessor.Instance.AccessData(update.packedMeshRendererIds);
        foreach (var state in SharedMemoryAccessor.Instance.AccessData(update.states))
        {
            if (state.renderableIndex < 0) break;
            var count = 0;
            for (var i = 0; i < state.lodCount; i++) count += levels[i].rendererCount;
            var renderers = new MeshInstance[count];
            for (var i = 0; i < count; i++) renderers[i] = GetMeshRenderer(ids[i]);
            LodGroups[state.renderableIndex].UpdateState(levels[..state.lodCount], renderers);
            levels = levels[state.lodCount..];
            ids = ids[count..];
        }
    }

    private MeshInstance GetMeshRenderer(int packedId)
    {
        if (packedId == -1) return null;
        IdPacker<MeshRendererType>.Unpack(packedId, out var id, out var type);
        return type is MeshRendererType.SkinnedMeshRenderer ? SkinnedMeshes.ElementAtOrDefault(id) : Meshes.ElementAtOrDefault(id);
    }
}
