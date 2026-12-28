using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Scene;

public class SkinnedMeshInstance : MeshInstance
{
    //every layer would need its own skeleton and deformed mesh
    protected override bool CanSplitLayers => false;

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
            if (GodotObject.IsInstanceValid(Node)) Node.GlobalTransformChanged += NodeOnGlobalTransformChanged;
        }
        public void UpdateTransform()
        {
            if (Manager?.Mesh is null) return;
            if (Manager.Mesh.AssetID == NullRid) return;
            var skin = Manager.Mesh.Skin;
            if (BoneIndex >= skin.Length) return;
            var skinValue = skin.ElementAtOrValue(BoneIndex, Transform3D.Identity);
            
            if (Node is null) RenderingServer.SkeletonBoneSetTransform(Manager.SkeletonRid, BoneIndex, skinValue);
            else RenderingServer.SkeletonBoneSetTransform(Manager.SkeletonRid, BoneIndex, (Manager.InverseGlobal * Node.GlobalTransform) * skinValue);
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
        if (SkeletonRid != NullRid && Mesh is not null) RenderingServer.InstanceAttachSkeleton(InstanceRid, SkeletonRid);
    }
    protected override void OnMeshChanged()
    {
        base.OnMeshChanged();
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
            if (_rootBone is not null) _rootBone.GlobalTransformChanged += RootBoneOnGlobalTransformChanged;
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
    private void RootBoneOnGlobalTransformChanged(TransformNode obj) => UpdateBounds();
    private void UpdateBounds()
    {
        if (InstanceRid == NullRid) return;
        var bounds = _bounds ?? new Aabb(); //an empty one resets it to the mesh's
        if (_bounds.HasValue && GodotObject.IsInstanceValid(_rootBone) && _rootBone != Base)
            bounds = Base.GlobalTransform.AffineInverse() * _rootBone.GlobalTransform * bounds;
        RenderingServer.InstanceSetCustomAabb(InstanceRid, bounds.IsFinite() ? bounds : new Aabb());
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
        //a new upload or another mesh has other blendshapes
        if (_deformed is not null && (_deformed.Blendshapes != Mesh.Blendshapes || _deformed.Variant != variant)) ReleaseDeformed();
        if (_deformed is null && IsDeformed(out _))
        {
            _deformed = Mesh.CreateDeformedMesh(variant);
            SetFrameWeights();
        }
        return _deformed?.Mesh ?? base.GetBaseMesh(variant);
    }
    private void ReleaseDeformed()
    {
        _deformed?.Blendshapes.Release(_deformed);
        _deformed = null;
    }
    private void UpdateInverseGlobal() => InverseGlobal = Base.GlobalTransform.AffineInverse();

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
