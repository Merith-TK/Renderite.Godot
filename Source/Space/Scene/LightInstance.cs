using Godot;
using Renderite.Shared;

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
        transform.Basis *= new Basis(new Quaternion(Vector3.Right, Mathf.Pi));
        RenderingServer.InstanceSetTransform(InstanceRid, transform);
    }

    public void SetType(RenderingServer.LightType type)
    {
        if (Type == type) return;
        InstanceValid = false;
        Type = type;
        var newRid = Create(type);
        RenderingServer.InstanceSetBase(InstanceRid, newRid);
        if (LightRid != new Rid()) RenderingServer.FreeRid(LightRid);
        LightRid = newRid;
        InstanceValid = true;
    }
    public void SetColor(Color color, float intensity, float range, float spotAngle) => SetColor(LightRid, Type, color, intensity, range, spotAngle);
    public void SetShadow(ShadowType shadow, float bias, float normalBias) => SetShadow(LightRid, shadow, bias, normalBias);

    //also used for the lights of LightsBufferInstance
    public static Rid Create(RenderingServer.LightType type) => type switch
    {
        RenderingServer.LightType.Directional => RenderingServer.DirectionalLightCreate(),
        RenderingServer.LightType.Spot => RenderingServer.SpotLightCreate(),
        _ => RenderingServer.OmniLightCreate(),
    };
    public static void SetColor(Rid light, RenderingServer.LightType type, Color color, float intensity, float range, float spotAngle)
    {
        //TODO: check for accuracy, some light settings don't exist in godot
        RenderingServer.LightSetColor(light, color);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Energy, intensity);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Range, range);
        //constants copied from here https://github.com/V-Sekai/unidot_importer/blob/main/object_adapter.gd#L5869
        //TODO: light cookies, how do they work for lights other than spot?
        switch (type)
        {
            case RenderingServer.LightType.Omni:
                RenderingServer.LightSetParam(light, RenderingServer.LightParam.Attenuation, 1f);
                break;
            case RenderingServer.LightType.Spot:
                RenderingServer.LightSetParam(light, RenderingServer.LightParam.Attenuation, 0.5f);
                RenderingServer.LightSetParam(light, RenderingServer.LightParam.SpotAttenuation, 0.333333333f);
                RenderingServer.LightSetParam(light, RenderingServer.LightParam.SpotAngle, spotAngle * 0.5f);
                break;
        }
    }
    public static void SetShadow(Rid light, ShadowType shadow, float bias, float normalBias)
    {
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowBias, bias);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowNormalBias, normalBias);
        RenderingServer.LightSetShadow(light, shadow != ShadowType.None); //hard and soft aren't distinguished between here
    }
}
