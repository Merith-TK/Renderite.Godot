using Godot;
using Renderite.Godot.Source.Cameras;
using Renderite.Shared;

namespace Renderite.Godot.Source.Scene;

public class LightInstance : AssetSceneInstance
{
    public Rid LightRid;
    public RenderingServer.LightType Type = (RenderingServer.LightType)(-1);
    public float Brightness;
    
    //lights shine on everything and for every camera, in unity they do even on a hidden layer
    protected override void UpdateLayerMask() => RenderingServer.InstanceSetLayerMask(InstanceRid, uint.MaxValue);

    protected override Transform3D GlobalTransform
    {
        get
        {
            var transform = Base.GlobalTransform;
            //the size of the node doesn't matter in unity, here it would break the shadows. godot's lights also point the other way
            transform.Basis = transform.Basis.Orthonormalized() * new Basis(new Quaternion(Vector3.Right, Mathf.Pi));
            return transform;
        }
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
    public void SetShadow(ShadowType shadow, float strength, float bias, float normalBias) => SetShadow(LightRid, shadow, strength, bias, normalBias);

    //also used for the lights of LightsBufferInstance
    public static Rid Create(RenderingServer.LightType type) => type switch
    {
        RenderingServer.LightType.Directional => CreateDirectional(),
        RenderingServer.LightType.Spot => RenderingServer.SpotLightCreate(),
        _ => RenderingServer.OmniLightCreate(),
    };
    private static Rid CreateDirectional()
    {
        var light = RenderingServer.DirectionalLightCreate();
        //the default of 0.5 is meant for the other types, godot doubles it for them. DirectionalLight3D sets this too
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Specular, 1f);
        RenderQuality.ApplyToDirectional(light);
        return light;
    }
    public static void SetColor(Rid light, RenderingServer.LightType type, Color color, float intensity, float range, float spotAngle)
    {
        //unity converts the color multiplied by the intensity to linear, so an intensity of 2 is 4.6 times as bright
        var linear = new Vector3(ToLinear(color.R * intensity), ToLinear(color.G * intensity), ToLinear(color.B * intensity));
        var energy = Mathf.Max(Mathf.Max(Mathf.Abs(linear.X), Mathf.Abs(linear.Y)), Mathf.Abs(linear.Z));
        if (energy > 0f) linear /= energy;
        if (intensity < 0f) (linear, energy) = (-linear, -energy); //these take light away
        RenderingServer.LightSetColor(light, new Color(linear.X, linear.Y, linear.Z).LinearToSrgb());
        //unity's lights get darker with 1 / (1 + 25 * (distance / range)^2). godot only has distance^-attenuation * (1 - (distance / range)^4)^2,
        //this is close to it from about 15% of the range on, and brighter than unity before that
        const float attenuation = 0.925f;
        if (type is not RenderingServer.LightType.Directional) energy *= 0.1f * Mathf.Pow(Mathf.Max(range, 0f), attenuation);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Energy, energy);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Range, range);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.Attenuation, attenuation);
        //TODO: light cookies, how do they work for lights other than spot?
        if (type is not RenderingServer.LightType.Spot) return;
        //fitted to unity's default cookie, which gets darker from 65% of the radius on
        var angle = Mathf.Min(spotAngle * 0.5f, 89f);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.SpotAttenuation, Mathf.Cos(Mathf.DegToRad(angle)) / 2.4f);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.SpotAngle, angle * 0.985f);
    }
    private static float ToLinear(float value)
    {
        var absolute = Mathf.Abs(value);
        absolute = absolute switch
        {
            <= 0.04045f => absolute / 12.92f,
            < 1f => Mathf.Pow((absolute + 0.055f) / 1.055f, 2.4f),
            _ => Mathf.Pow(absolute, 2.2f), //what unity does above 1
        };
        return value < 0f ? -absolute : absolute;
    }
    public static void SetShadow(Rid light, ShadowType shadow, float strength, float bias, float normalBias)
    {
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowOpacity, Mathf.Clamp(strength, 0f, 1f));
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowBias, bias);
        RenderingServer.LightSetParam(light, RenderingServer.LightParam.ShadowNormalBias, normalBias);
        RenderingServer.LightSetShadow(light, shadow != ShadowType.None); //hard and soft aren't distinguished between here
    }

    public override void Cleanup()
    {
        base.Cleanup();
        if (LightRid != new Rid()) RenderingServer.FreeRid(LightRid);
    }
}
