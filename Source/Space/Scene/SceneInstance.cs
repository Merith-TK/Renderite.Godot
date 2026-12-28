using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.NativeInterop;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

public class SceneInstance
{
    public TransformNode Base { get; private set; }
    public Rid InstanceRid { get; private set; }
    public bool Initialized { get; private set; }
    public bool InstanceValid
    {
        get;
        set
        {
            if (field == value) return;
            if (value) UpdateTransform();
            field = value;
            if (value) OnVisibilityChanged();
        }
    }

    public SceneInstance(TransformNode b) => Initialize(b);
    public SceneInstance()
    {
    }
    public void Initialize(TransformNode b)
    {
        if (Initialized) return;
        Base = b;
        InstanceRid = RenderingServer.InstanceCreate();
        RenderingServer.InstanceSetScenario(InstanceRid, Main.Scenario);
        Base.GlobalTransformChanged += BaseOnGlobalTransformChanged;
        Base.VisibilityChanged += OnVisibilityChanged;
        Base.LayerChanged += OnLayerChanged;
        OnInitialize();
        UpdateLayerMask();
        Initialized = true;
    }
    protected virtual void OnInitialize()
    {
        
    }
    private void OnLayerChanged(TransformNode obj) => UpdateLayerMask();
    protected virtual void UpdateLayerMask()
    {
    }
    protected virtual void OnVisibilityChanged()
    {
        if (InstanceValid) RenderingServer.InstanceSetVisible(InstanceRid, IsShown);
    }
    protected virtual bool IsShown => Base.IsVisibleInTree();
    protected virtual Transform3D GlobalTransform => Base.GlobalTransform;

    protected virtual void UpdateTransform()
    { 
        RenderingServer.InstanceSetTransform(InstanceRid, GlobalTransform);
    }
    protected virtual void BaseOnGlobalTransformChanged(TransformNode obj) => UpdateTransform();

    public virtual void Cleanup()
    {
        Base.GlobalTransformChanged -= BaseOnGlobalTransformChanged;
        Base.VisibilityChanged -= OnVisibilityChanged;
        Base.LayerChanged -= OnLayerChanged;
        Base = null;
        RenderingServer.FreeRid(InstanceRid);
        InstanceRid = new Rid();
        Initialized = false;
        InstanceValid = false;
    }
}

public class SceneInstanceList<T>(RenderSpace renderSpace) : List<T>
    where T : SceneInstance, new()
{
    private readonly RenderSpace _renderSpace = renderSpace;

    public void CleanupAll()
    {
        foreach (var instance in this) instance.Cleanup();
        Clear();
    }

    public void HandleAdditionRemoval(RenderablesUpdate update)
    {
        if (!update.removals.IsEmpty)
        {
            var removals = SharedMemoryAccessor.Instance.AccessData(update.removals);
            foreach (var remove in removals)
            {
                if (remove < 0) break;
                if (remove >= this.Count) continue;
                this[remove].Cleanup();
                this[remove] = this.Last();
                this.RemoveAt(this.Count - 1);
            }
        }
        if (!update.additions.IsEmpty)
        {
            var additions = SharedMemoryAccessor.Instance.AccessData(update.additions);

            foreach (var addition in additions)
            {
                if (addition < 0) break;
                if (addition >= _renderSpace.Nodes.Count) continue;
                var node = _renderSpace.Nodes[addition];
                if (!GodotObject.IsInstanceValid(node)) throw new Exception();
                var instance = new T();
                instance.Initialize(node);
                this.Add(instance);
            }
        }
    }
}
