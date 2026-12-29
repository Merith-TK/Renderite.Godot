using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

/// <summary>
/// Calculates the ambient light from a reflection probe for the host. That takes a few frames, until then the host is told to ask again
/// </summary>
public class ReflectionProbeSH2Instance : SceneInstance
{
    private ReflectionProbeInstance _probe;
    private int _version;
    private bool _isRunning;
    private bool _isDone;
    private RenderSH2? _result;

    /// <summary>
    /// Fills in the result, which is what the host reads. An outdated one is fine if the probe is still being rendered, because the host asks
    /// again after that. Waiting for the newest would take forever with skies that change all the time
    /// </summary>
    public void Compute(ref ReflectionProbeSH2Task task, ReflectionProbeInstance probe)
    {
        task.result = ComputeResult.Postpone;
        if (probe is null)
        {
            task.result = ComputeResult.Failed;
            return;
        }
        if (_isDone && _probe == probe && (_version == probe.Version || probe.WillRenderAgain))
        {
            _isDone = false;
            task.result = _result.HasValue ? ComputeResult.Computed : ComputeResult.Failed;
            task.resultData = _result.GetValueOrDefault();
            return;
        }
        if (_isRunning || probe.Source is not { } source) return;
        if (!source.supported)
        {
            task.result = ComputeResult.Failed;
            return;
        }
        (_probe, _version, _isRunning, _isDone) = (probe, probe.Version, true, false);
        CubemapProcessor.ComputeAmbient(source.texture, source.size, source.srgb, result => (_result, _isRunning, _isDone) = (result, false, true));
    }

    protected override void OnVisibilityChanged() { }
    protected override void UpdateTransform() { }
}
