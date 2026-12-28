using Godot;

namespace Renderite.Godot.Source.Scene;

public class LightInstance : AssetSceneInstance
{
    public Rid LightRid;
    public RenderingServer.LightType Type = (RenderingServer.LightType)(-1);
    public float Brightness;
    
    //lights shine on everything and for every camera, in unity they do even on a hidden layer
    protected override void UpdateLayerMask() => RenderingServer.InstanceSetLayerMask(InstanceRid, uint.MaxValue);

    protected override void BaseOnGlobalTransformChanged(TransformNode obj)
    {
        var transform = obj.GlobalTransform;
        //the size of the node doesn't matter in unity, here it would break the shadows
        transform.Basis = transform.Basis.Orthonormalized() * new Basis(new Quaternion(Vector3.Right, Mathf.Pi));
        RenderingServer.InstanceSetTransform(InstanceRid, transform);
    }
}
