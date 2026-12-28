using System.Linq;
using Godot;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace
{
    public SceneInstanceList<ReflectionProbeInstance> ReflectionProbes { get; private set; }
    private SceneInstanceList<ReflectionProbeSH2Instance> _reflectionProbeSH2s;

    private void InitializeProbes()
    {
        ReflectionProbes = new SceneInstanceList<ReflectionProbeInstance>(this);
        _reflectionProbeSH2s = new SceneInstanceList<ReflectionProbeSH2Instance>(this);
    }
    private void CleanupProbes()
    {
        ReflectionProbes.CleanupAll();
        _reflectionProbeSH2s.CleanupAll();
    }

    private void HandleProbesUpdate(RenderSpaceUpdate data)
    {
        if (data.reflectionProbesUpdate is not null)
        {
            var update = data.reflectionProbesUpdate;
            ReflectionProbes.HandleAdditionRemoval(update);
            if (!update.states.IsEmpty)
                foreach (var state in SharedMemoryAccessor.Instance.AccessData(update.states))
                {
                    if (state.renderableIndex < 0) break;
                    ReflectionProbes[state.renderableIndex].UpdateState(state);
                }
            if (!update.changedProbesToRender.IsEmpty)
                foreach (var request in SharedMemoryAccessor.Instance.AccessData(update.changedProbesToRender))
                {
                    if (request.renderableIndex < 0) break;
                    var id = request.uniqueId;
                    ReflectionProbes[request.renderableIndex].Request(success => RendererManager.Instance.AddRenderedProbe(
                        new ReflectionProbeChangeRenderResult { renderSpaceId = Id, renderProbeUniqueId = id, requireReset = !success }));
                }
        }
        foreach (var probe in ReflectionProbes) probe.Update();

        if (data.reflectionProbeSH2Taks is not null)
        {
            _reflectionProbeSH2s.HandleAdditionRemoval(data.reflectionProbeSH2Taks);
            if (!data.reflectionProbeSH2Taks.tasks.IsEmpty)
                foreach (ref var task in SharedMemoryAccessor.Instance.AccessData(data.reflectionProbeSH2Taks.tasks))
                {
                    if (task.renderableIndex < 0) break;
                    //the host crashes if there's no result
                    task.result = ComputeResult.Failed;
                    _reflectionProbeSH2s[task.renderableIndex].Compute(ref task, ReflectionProbes.ElementAtOrDefault(task.reflectionProbeRenderableIndex));
                }
        }

        if (data.reflectionProbeRenderTasks is null) return;
        foreach (var task in data.reflectionProbeRenderTasks)
        {
            if (ReflectionProbes.ElementAtOrDefault(task.renderableIndex) is { } probe)
                probe.Bake(task, (task.excludeTransformIds ?? []).Select(i => Nodes.ElementAtOrDefault(i)).ToArray());
            else ReflectionProbeInstance.SendResult(task.renderTaskId, false);
        }
    }
}
