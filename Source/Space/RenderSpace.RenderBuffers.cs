using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace
{
    public SceneInstanceList<BillboardBufferInstance> Billboards;
    public SceneInstanceList<MeshBufferInstance> MeshBuffers;
    public SceneInstanceList<TrailBufferInstance> Trails;
    public SceneInstanceList<LightsBufferInstance> LightsBuffers;

    private void InitializeRenderBuffers()
    {
        Billboards = new SceneInstanceList<BillboardBufferInstance>(this);
        MeshBuffers = new SceneInstanceList<MeshBufferInstance>(this);
        Trails = new SceneInstanceList<TrailBufferInstance>(this);
        LightsBuffers = new SceneInstanceList<LightsBufferInstance>(this);
    }
    private void CleanupRenderBuffers()
    {
        Billboards.CleanupAll();
        MeshBuffers.CleanupAll();
        Trails.CleanupAll();
        LightsBuffers.CleanupAll();
    }

    private void HandleRenderBuffersUpdate(RenderSpaceUpdate data)
    {
        if (data.billboardBuffersUpdate is { } billboards)
        {
            Billboards.HandleAdditionRemoval(billboards);
            if (!billboards.states.IsEmpty)
                foreach (var state in SharedMemoryAccessor.Instance.AccessData(billboards.states))
                {
                    if (state.renderableIndex < 0) break;
                    Billboards[state.renderableIndex].UpdateState(state, IsOverlay);
                }
        }
        if (data.meshRenderBuffersUpdate is { } meshes)
        {
            MeshBuffers.HandleAdditionRemoval(meshes);
            if (!meshes.states.IsEmpty)
                foreach (var state in SharedMemoryAccessor.Instance.AccessData(meshes.states))
                {
                    if (state.renderableIndex < 0) break;
                    MeshBuffers[state.renderableIndex].UpdateState(state, IsOverlay);
                }
        }
        if (data.trailRenderersUpdate is { } trails)
        {
            Trails.HandleAdditionRemoval(trails);
            if (!trails.states.IsEmpty)
                foreach (var state in SharedMemoryAccessor.Instance.AccessData(trails.states))
                {
                    if (state.renderableIndex < 0) break;
                    Trails[state.renderableIndex].UpdateState(state, IsOverlay);
                }
        }
        if (data.lightsBufferRenderersUpdate is { } lights)
        {
            LightsBuffers.HandleAdditionRemoval(lights);
            if (!lights.states.IsEmpty)
                foreach (var state in SharedMemoryAccessor.Instance.AccessData(lights.states))
                {
                    if (state.renderableIndex < 0) break;
                    LightsBuffers[state.renderableIndex].UpdateState(state);
                }
        }
    }
}
