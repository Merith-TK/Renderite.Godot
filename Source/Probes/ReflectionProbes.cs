using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Scene;

namespace Renderite.Godot.Source;

/// <summary>
/// What a shader needs to know about one probe
/// </summary>
/// <param name="Texture">A cubemap in unity's space, with smaller mips for rougher surfaces</param>
/// <param name="Projected">Whether the cubemap is on the sides of the box, instead of far away</param>
public readonly record struct ProbeValues(Rid Texture, bool IsSrgb, Aabb Box, Vector3 Position, bool Projected, float Brightness, int Importance, float BlendDistance, long Order)
{
    /// <param name="share">How much this hides the probes after it, null to calculate it for every pixel</param>
    public Projection Pack(float? share)
    {
        Vector3 start = Box.Position, end = Box.End;
        return new Projection(new Vector4(start.X, start.Y, start.Z, share ?? 0f), new Vector4(end.X, end.Y, end.Z, Brightness),
            new Vector4(Position.X, Position.Y, Position.Z, Projected ? 1f : 0f), new Vector4(IsSrgb ? 1f : 0f, share.HasValue ? 1f : 0f, BlendDistance, 0f));
    }
}

/// <summary>
/// The probes that a surface reflects, the ones on top first
/// </summary>
/// <param name="Share">How much of the first one is used, null if that's calculated for every pixel</param>
public sealed record ProbeSet(ProbeValues[] Probes, float? Share)
{
    /// <summary>
    /// As many as ResoniteProbes.gdshaderinc has
    /// </summary>
    public const int MaxProbes = 4;
    private static readonly StringName[] TextureNames = Enumerable.Range(0, MaxProbes).Select(i => new StringName($"renderite_probe{i}")).ToArray();
    private static readonly StringName[] DataNames = Enumerable.Range(0, MaxProbes).Select(i => new StringName($"renderite_probe{i}_data")).ToArray();
    private static readonly StringName CountName = ReflectionProbes.CountParameter;

    private (StringName name, Variant value)[] _parameters;
    /// <summary>
    /// The uniforms in ResoniteProbes.gdshaderinc
    /// </summary>
    public (StringName name, Variant value)[] Parameters => _parameters ??= GetParameters().ToArray();
    private IEnumerable<(StringName name, Variant value)> GetParameters()
    {
        yield return (CountName, Probes.Length);
        for (var i = 0; i < MaxProbes; i++) yield return (TextureNames[i], i < Probes.Length ? Probes[i].Texture : new Rid());
        for (var i = 0; i < Probes.Length; i++) yield return (DataNames[i], Probes[i].Pack(Share.HasValue ? i == 0 ? Share : 1f : null));
    }

    public bool Equals(ProbeSet other) => other is not null && Share == other.Share && Probes.AsSpan().SequenceEqual(other.Probes);
    public override int GetHashCode() => HashCode.Combine(Probes.Length, Probes.FirstOrDefault(), Share);
}
/// <summary>
/// What a renderer reflects, depending on the material (MaterialInstance.ProbesPerObject)
/// </summary>
public sealed record MeshProbes(ProbeSet PerObject, ProbeSet PerPixel)
{
    public ProbeSet Get(MaterialInstance material) => material.ProbesPerObject ? PerObject : PerPixel;
}

/// <summary>
/// Picks the reflection probes for every renderer, by the same rules as unity (measured, they aren't documented exactly). There are two kinds, since
/// resonite uses unity's deferred rendering: opaque standard materials blend all probes per pixel. Transparent ones, and shaders that can't be
/// deferred, use the two that fit the whole object best
/// </summary>
public static class ReflectionProbes
{
    public const string CountParameter = "renderite_probe_count";
    public const string PerObjectParameter = "renderite_probes_per_object";

    /// <summary>
    /// For everything that's only inside of probes that cover the whole world, which is nearly everything in most worlds. Set on the materials
    /// themselves, while other renderers need copies. Null before the first frame, then shaders use godot's sky
    /// </summary>
    public static volatile MeshProbes Default;

    private static ProbeValues[] _probes = [];
    private static bool _anyLocal;
    private static readonly HashSet<MeshInstance> Changed = [];

    /// <summary>
    /// Has to be called when the bounds of a renderer changed
    /// </summary>
    public static void Invalidate(MeshInstance mesh)
    {
        if (_anyLocal) Changed.Add(mesh);
    }

    //a probe that contains this is considered to cover the whole world
    private static readonly Aabb World = new(Vector3.One * -5000f, Vector3.One * 10000f);

    /// <summary>
    /// Called every frame, after everything else has been updated
    /// </summary>
    public static void Update(ICollection<RenderSpace> spaces)
    {
        var probes = spaces.SelectMany(i => i.ReflectionProbes).Select(i => i.Values).OfType<ProbeValues>().ToArray();
        if (Default is null || !probes.SequenceEqual(_probes))
        {
            _probes = probes;
            var isLocal = probes.Any(i => !i.Box.Encloses(World));
            var update = isLocal || _anyLocal;
            _anyLocal = isLocal;
            var newDefault = Select(World, probes.Where(i => i.Box.Encloses(World)).ToArray());
            if (!newDefault.Equals(Default))
            {
                Default = newDefault;
                MaterialInstance.UpdateAllDefaultProbes();
            }
            if (update)
                foreach (var mesh in spaces.SelectMany(i => i.Meshes.Concat(i.SkinnedMeshes))) Changed.Add(mesh);
        }
        if (Changed.Count == 0) return;
        foreach (var mesh in Changed)
        {
            if (!mesh.Initialized || mesh.Mesh is null) continue;
            var set = _anyLocal ? Select(mesh.GlobalBounds, _probes) : Default;
            mesh.Probes = set.Equals(Default) ? null : set;
        }
        Changed.Clear();
    }

    private static MeshProbes Select(Aabb bounds, IReadOnlyCollection<ProbeValues> probes) => new(SelectPerObject(bounds, probes), SelectPerPixel(bounds, probes));

    /// <summary>
    /// The two most important probes, then the ones that cover the most of the object, then the smallest ones. One that's more important or inside of the
    /// other one is used as far as it covers the object, others are mixed by how much they cover
    /// </summary>
    private static ProbeSet SelectPerObject(Aabb bounds, IReadOnlyCollection<ProbeValues> probes)
    {
        var best = probes.Select(i => (probe: i, covered: Covered(bounds, i.Box))).Where(i => i.covered > 0f)
            .OrderByDescending(i => i.probe.Importance).ThenByDescending(i => i.covered).ThenBy(i => i.probe.Box.Volume).Take(2).ToArray();
        if (best.Length < 2) return new ProbeSet(best.Select(i => i.probe).ToArray(), 1f);
        var (first, second) = (best[0], best[1]);
        float share;
        if (first.probe.Importance != second.probe.Importance) share = first.covered;
        else if (second.probe.Box.Encloses(first.probe.Box)) share = first.covered;
        else if (first.probe.Box.Encloses(second.probe.Box)) share = 1f - second.covered;
        else share = first.covered / (first.covered + second.covered);
        //every different value is another material
        share = Mathf.Round(share * 64f) / 64f;
        if (share >= 1f) return new ProbeSet([first.probe], 1f);
        return share <= 0f ? new ProbeSet([second.probe], 1f) : new ProbeSet([first.probe, second.probe], share);
    }

    /// <summary>
    /// More important probes are on top, then smaller ones, then newer ones. Each one fades out over its blend distance, outside of the box
    /// </summary>
    private static ProbeSet SelectPerPixel(Aabb bounds, IReadOnlyCollection<ProbeValues> probes)
    {
        var used = new List<ProbeValues>();
        foreach (var probe in probes.Where(i => Covered(bounds, i.Box.Grow(i.BlendDistance)) > 0f)
                     .OrderByDescending(i => i.Importance).ThenBy(i => i.Box.Volume).ThenByDescending(i => i.Order))
        {
            used.Add(probe);
            //hides all others
            if (probe.Box.Encloses(bounds)) break;
        }
        if (used.Count > ProbeSet.MaxProbes)
        {
            var largest = used.OrderByDescending(i => Covered(bounds, i.Box.Grow(i.BlendDistance))).Take(ProbeSet.MaxProbes).ToHashSet();
            used.RemoveAll(i => !largest.Contains(i));
        }
        return new ProbeSet(used.ToArray(), null);
    }

    private static float Covered(Aabb bounds, Aabb box)
    {
        var covered = 1f;
        Vector3 start = bounds.Position.Max(box.Position), end = bounds.End.Min(box.End);
        for (var i = 0; i < 3; i++)
        {
            if (end[i] < start[i]) return 0f;
            if (bounds.Size[i] > 0f) covered *= (end[i] - start[i]) / bounds.Size[i];
        }
        //so touching the edge from inside counts as inside
        return covered > 0.9999f ? 1f : covered;
    }
}
