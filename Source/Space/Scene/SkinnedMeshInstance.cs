using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Scene;

public class SkinnedMeshInstance : MeshInstance
{
    public class Bone
    {
        public TransformNode Node;
        public int BoneIndex;
        public SkinnedMeshInstance Manager;

        public Bone(TransformNode node, int bone, SkinnedMeshInstance manager)
        {
            Node = node;
            BoneIndex = bone;
            Manager = manager;
            if (GodotObject.IsInstanceValid(Node) && !manager.IsCopy) Node.GlobalTransformChanged += NodeOnGlobalTransformChanged;
        }
        public void UpdateTransform()
        {
            if (Manager?.Mesh is null) return;
            if (Manager.Mesh.AssetID == NullRid) return;
            var skin = Manager.Mesh.Skin;
            if (BoneIndex >= skin.Length) return;
            var skinValue = skin.ElementAtOrValue(BoneIndex, Transform3D.Identity);
            
            if (Manager.IsCopy && Node is not null && !GodotObject.IsInstanceValid(Node)) return;
            if (Node is null) RenderingServer.SkeletonBoneSetTransform(Manager.SkeletonRid, BoneIndex, skinValue);
            else RenderingServer.SkeletonBoneSetTransform(Manager.SkeletonRid, BoneIndex, (Manager.InverseGlobal * Manager.GetGlobalTransform(Node)) * skinValue);
        }
        private void NodeOnGlobalTransformChanged(TransformNode obj) => UpdateTransform();
        public void Cleanup()
        {
            if (GodotObject.IsInstanceValid(Node)) Node.GlobalTransformChanged -= NodeOnGlobalTransformChanged;
            BoneIndex = -1;
            Node = null;
            Manager = null;
        }
    }

    public void UpdateAllTransforms()
    {
        if (TrackedBones is null || Mesh is null || SkeletonRid == NullRid) return;
        RenderingServer.SkeletonAllocateData(SkeletonRid, Mesh.Skin.Length);
        if (InstanceRid != NullRid && Mesh.AssetID != NullRid)
            foreach (var bone in TrackedBones)
                bone?.UpdateTransform();
    }

    protected override void OnMeshAssetChanged()
    {
        base.OnMeshAssetChanged();
        UpdateAllTransforms();
    }
    protected override void OnBaseChanged()
    {
        base.OnBaseChanged();
        //the base can switch to a variant or deformed mesh, make sure the skeleton follows
        if (SkeletonRid == NullRid || Mesh is null) return;
        RenderingServer.InstanceAttachSkeleton(InstanceRid, SkeletonRid);
        foreach (var layer in Layers) RenderingServer.InstanceAttachSkeleton(layer, SkeletonRid);
        UpdateBounds();
    }
    protected override void OnMeshChanged()
    {
        base.OnMeshChanged();
        if (Mesh is null)
        {
            ReleaseDeformed();
            return;
        }
        if (Mesh.AssetID != NullRid) RenderingServer.InstanceAttachSkeleton(InstanceRid, SkeletonRid); //TODO is this needed
        UpdateAllTransforms();
    }

    public Bone[] TrackedBones
    {
        get;
        set
        {
            field = value;
            UpdateAllTransforms();
        }
    }

    private TransformNode _rootBone;
    private Aabb? _bounds;
    /// <summary>
    /// What the bounds are relative to, null for the renderer itself
    /// </summary>
    public void SetRootBone(TransformNode node)
    {
        if (_rootBone != node)
        {
            if (GodotObject.IsInstanceValid(_rootBone)) _rootBone.GlobalTransformChanged -= RootBoneOnGlobalTransformChanged;
            _rootBone = node;
            if (_rootBone is not null && !IsCopy) _rootBone.GlobalTransformChanged += RootBoneOnGlobalTransformChanged;
        }
        UpdateBounds();
    }
    /// <summary>
    /// The mesh's own bounds don't know about bones, so the host calculates them. It sends invalid ones until the mesh is loaded
    /// </summary>
    public void SetBounds(Aabb bounds)
    {
        _bounds = bounds.IsFinite() && bounds.Size is { X: >= 0, Y: >= 0, Z: >= 0 } ? bounds : null;
        UpdateBounds();
    }
    /// <summary>
    /// For meshes whose bounds are calculated here every frame instead of by the host
    /// </summary>
    public void SetGlobalBounds(Aabb bounds)
    {
        var node = GodotObject.IsInstanceValid(_rootBone) ? _rootBone : Base;
        SetBounds(node.GlobalTransform.AffineInverse() * bounds);
    }
    public override (TransformNode node, Aabb bounds)? LocalBounds =>
        _bounds is { } bounds ? (GodotObject.IsInstanceValid(_rootBone) ? _rootBone : Base, bounds) : base.LocalBounds;
    private void RootBoneOnGlobalTransformChanged(TransformNode obj) => UpdateBounds();
    public override Aabb GlobalBounds => (GodotObject.IsInstanceValid(_rootBone) ? _rootBone : Base).GlobalTransform * (_bounds ?? Mesh.Bounds);
    private void UpdateBounds()
    {
        if (InstanceRid == NullRid) return;
        ReflectionProbes.Invalidate(this);
        var bounds = _bounds ?? new Aabb(); //an empty one resets it to the mesh's
        if (_bounds.HasValue && GodotObject.IsInstanceValid(_rootBone) && _rootBone != Base)
            bounds = GlobalTransform.AffineInverse() * GetGlobalTransform(_rootBone) * bounds;
        if (!bounds.IsFinite()) bounds = new Aabb();
        RenderingServer.InstanceSetCustomAabb(InstanceRid, bounds);
        foreach (var layer in Layers) RenderingServer.InstanceSetCustomAabb(layer, bounds);
    }

    /// <summary>
    /// Bounds around all bones at their current position, in global space. Every vertex is somewhere between the positions its
    /// bones would move it to, so it's always inside. Larger than what unity calculates from the vertices
    /// </summary>
    public Aabb? ComputeGlobalBounds()
    {
        if (Mesh is null || Mesh.AssetID == NullRid) return null;
        var skin = Mesh.Skin;
        var mesh = _deformed is null ? Mesh.Bounds : _deformed.Blendshapes.Expand(Mesh.Bounds, _frameWeights);
        Aabb? result = null;
        foreach (var bone in TrackedBones ?? [])
        {
            if (bone is null || bone.BoneIndex >= skin.Length || !GodotObject.IsInstanceValid(bone.Node)) continue;
            var box = bone.Node.GlobalTransform * skin[bone.BoneIndex] * mesh;
            result = result?.Merge(box) ?? box;
        }
        return result ?? Base.GlobalTransform * mesh;
    }

    public Rid SkeletonRid;
    public Transform3D InverseGlobal { get; private set; }

    public Dictionary<int, float> BlendShapeValues = new();

    protected override void OnInitialize()
    {
        base.OnInitialize();
        SkeletonRid = RenderingServer.SkeletonCreate();
        RenderingServer.InstanceAttachSkeleton(InstanceRid, SkeletonRid);
        UpdateInverseGlobal(); //the node may never move again
    }
    protected override void BaseOnGlobalTransformChanged(TransformNode obj)
    {
        if (IsCopy) return; //UpdateCopy does it
        base.BaseOnGlobalTransformChanged(obj);
        UpdateInverseGlobal();
        UpdateAllTransforms();
        UpdateBounds();
    }
    private DeformedMesh _deformed;
    private float[] _frameWeights;
    private bool IsDeformed(out MeshBlendshapes blendshapes)
    {
        blendshapes = Mesh?.Blendshapes;
        if (blendshapes is null) return false;
        if (_frameWeights?.Length != blendshapes.FrameCount) _frameWeights = new float[blendshapes.FrameCount];
        return blendshapes.GetFrameWeights(BlendShapeValues, _frameWeights);
    }
    /// <summary>
    /// Call this after changing BlendShapeValues. It's fine if the mesh isn't there yet
    /// </summary>
    public void UpdateBlendShapes()
    {
        _blendShapeVersion++;
        if (!InstanceValid) return;
        //most meshes are never deformed and don't need a copy
        if (_deformed is null)
        {
            if (IsDeformed(out _)) UpdateMaterials();
            return;
        }
        IsDeformed(out _);
        SetFrameWeights();
    }
    private void SetFrameWeights() => _deformed.SetWeights(_frameWeights, OnDeformed);
    //godot only applies the bones again if one of them changed
    private void OnDeformed() => TrackedBones?.FirstOrDefault()?.UpdateTransform();

    protected override Rid GetBaseMesh(MeshVariant variant)
    {
        PrepareDeformed(variant, false);
        return _deformed?.GetMesh(0) ?? base.GetBaseMesh(variant);
    }
    protected override Rid GetLayerMesh(MeshVariant variant, int surface)
    {
        PrepareDeformed(variant, true);
        return _deformed?.GetMesh(surface) ?? base.GetLayerMesh(variant, surface);
    }
    private void PrepareDeformed(MeshVariant variant, bool split)
    {
        //a new upload or another mesh has other blendshapes
        if (_deformed is not null && (_deformed.Blendshapes != Mesh.Blendshapes || _deformed.Kind != (variant, split))) ReleaseDeformed();
        if (_deformed is not null || !IsDeformed(out _)) return;
        _deformed = Mesh.CreateDeformedMesh(variant, split);
        SetFrameWeights();
    }
    private void ReleaseDeformed()
    {
        _deformed?.Blendshapes.Release(_deformed);
        _deformed = null;
    }
    private void UpdateInverseGlobal() => InverseGlobal = GlobalTransform.AffineInverse();

    /// <summary>
    /// The overrides that affect the bones. Others only move the bones' nodes, unity doesn't calculate the mesh again for them
    /// </summary>
    public readonly List<TransformOverrideInstance> TransformOverrides = [];
    private bool HasBones => TrackedBones is { Length: > 0 };
    protected override uint MovedContexts => HasBones ? TransformOverrides.Aggregate(0u, (sum, i) => sum | ViewContexts.Bit(i.Context)) : base.MovedContexts;
    //with bones it doesn't matter where the renderer is
    protected override Transform3D GlobalTransform => HasBones ? Base.GlobalTransform : base.GlobalTransform;
    private Transform3D GetGlobalTransform(TransformNode node) =>
        _bonesAreMoved ? node.GetGlobalTransform(CopyContext) : node.GlobalTransform;

    private bool _bonesAreMoved;
    private Bone[] _originalBones;
    private int _blendShapeVersion;
    private int _originalBlendShapeVersion = -1;
    protected override MeshInstance CreateSame() => new SkinnedMeshInstance();
    public override void UpdateCopy()
    {
        var original = (SkinnedMeshInstance)Original;
        _bonesAreMoved = original.TransformOverrides.Any(i => i.Context == CopyContext);
        if (_originalBones != original.TrackedBones)
        {
            _originalBones = original.TrackedBones;
            foreach (var bone in TrackedBones ?? []) bone.Cleanup();
            TrackedBones = _originalBones?.Select(i => new Bone(i.Node, i.BoneIndex, this)).ToArray();
        }
        base.UpdateCopy();
        if (_originalBlendShapeVersion != original._blendShapeVersion)
        {
            _originalBlendShapeVersion = original._blendShapeVersion;
            BlendShapeValues = original.BlendShapeValues;
            UpdateBlendShapes();
        }
        UpdateInverseGlobal();
        UpdateAllTransforms();
        _bounds = original._bounds;
        SetRootBone(original._rootBone);
    }

    public override void Cleanup()
    {
        base.Cleanup();
        ReleaseDeformed();
        SetRootBone(null);
        _bounds = null;
        RenderingServer.FreeRid(SkeletonRid);
        SkeletonRid = NullRid;
        foreach (var bone in TrackedBones ?? []) bone.Cleanup();
    }
}
