using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Godot.NativeInterop;
using Renderite.Godot.Source.Helpers;
using Renderite.Godot.Source.Scene;
using Renderite.Godot.Source.SharedMemory;
using Renderite.Shared;

namespace Renderite.Godot.Source;

public partial class RenderSpace : Node3D
{
    public int Id;
    public bool IsActive;
    public bool IsOverlay;
    public bool IsPrivate;
    public bool ViewPositionIsExternal;
    public int SkyboxMaterialAssetId = -1;
    public Vector3 RootPosition;
    public Quaternion RootRotation;
    public Vector3 RootScale;
    public bool OverridePosition;
    public Vector3 OverridenPosition;
    public Quaternion OverridenRotation;
    public Vector3 OverridenScale;
    public readonly List<TransformNode> Nodes = [];
    public readonly SceneInstanceList<MeshInstance> Meshes;
    public readonly SceneInstanceList<SkinnedMeshInstance> SkinnedMeshes;
    public readonly SceneInstanceList<LightInstance> Lights;
    private bool _lastPrivate;
    private bool _lastActive;
    public Transform3D RootTransform => TransformHelpers.TransformFromTRS(RootPosition, FilterRotation(RootRotation), FilterScale(RootScale));

    public RenderSpace()
    {
        Meshes = new SceneInstanceList<MeshInstance>(this);
        SkinnedMeshes = new SceneInstanceList<SkinnedMeshInstance>(this);
        Lights = new SceneInstanceList<LightInstance>(this);
    }

    // Overlay spaces (userspace: dashboard + local space) are
    // positioned against the head ROOT transform. The Unity
    // reference (Renderite.Unity RenderSpace.UpdateOverlayPositioning,
    // called with activeOutput.transform) is:
    //   root.position   = reference.position - RootPosition
    //   root.rotation   = reference.rotation * RootRotation
    //   root.localScale = reference.localScale
    // activeOutput.transform is the head root, whose transform
    // Unity sets from the active world space's rootTransform
    // (HeadOutput.UpdatePositioning); the camera is a child of it
    // and freecam override moves only the camera child, not the
    // root. So the reference here must be the active space's
    // RootTransform, NOT HeadOutputManager.GlobalTransform: the
    // Godot head node carries an extra rotateY(PI) camera flip
    // (Godot cameras face -Z) and conflates override view, which
    // rotated the whole overlay 180 degrees in yaw (dashboard
    // behind/mirrored, loading bar scuffed; Zach's 2026-12-28 run).
    //
    // Dashboard vs localspace is not a data distinction: there is
    // one overlay space kind, and its rootTransform is the head
    // pose inside that space. Subtracting it puts the overlay
    // origin at the user's feet (local space at origin, as Zach
    // described) while dashboard content, which the host places
    // near the head inside the space, lands on the screen/head.
    // isPrivate only selects Unity's private layer; it does not
    // change positioning.
    // Unity HeadOutput.FilterScale: a zero (placeholder) scale
    // means identity, not collapse. The host sends rootScale
    // (0,0,0) on a space's first update (Zach's log: overlay
    // space 1 rootScale=(0,0,0)); treating that literally
    // collapses the head/overlay basis to zero.
    public static Vector3 FilterScale(Vector3 scale) =>
        Mathf.Min(scale.X, Mathf.Min(scale.Y, scale.Z)) <= 1e-8f ? Vector3.One : scale;

    // Placeholder root rotation arrives as the zero quaternion,
    // which is not a rotation; Basis(zero) is a zero basis.
    // Treat it as identity, same placeholder logic as scale.
    public static Quaternion FilterRotation(Quaternion rotation) =>
        rotation.LengthSquared() <= 1e-8f ? Quaternion.Identity : rotation.Normalized();

    public void UpdateOverlayPositioning(Transform3D referenceTransform)
    {
        if (!IsOverlay) return;
        var rotation = referenceTransform.Basis.GetRotationQuaternion() * FilterRotation(RootRotation);
        var scale = FilterScale(referenceTransform.Basis.Scale);
        Transform = TransformHelpers.TransformFromTRS(
            referenceTransform.Origin - RootPosition, rotation, scale);
    }

    public void HandleUpdate(RenderSpaceUpdate data)
    {
        IsActive = data.isActive;
        IsOverlay = data.isOverlay;
        IsPrivate = data.isPrivate;
        ViewPositionIsExternal = data.viewPositionIsExternal;
        SkyboxMaterialAssetId = data.skyboxMaterialAssetId;

        if (IsActive != _lastActive)
        {
            _lastActive = IsActive;
            Visible = IsActive;
        }

        RootPosition = data.rootTransform.position.ToGodot();
        RootRotation = data.rootTransform.rotation.ToGodot();
        RootScale = data.rootTransform.scale.ToGodotLiteral(); //we don't want to convert (1,1,1) to (-1,1,1)

        OverridePosition = data.overrideViewPosition;
        OverridenPosition = data.overridenViewTransform.position.ToGodot();
        OverridenRotation = data.overridenViewTransform.rotation.ToGodot();
        OverridenScale = data.overridenViewTransform.scale.ToGodotLiteral();

        if (data.transformsUpdate is not null) HandleTransformUpdate(data.transformsUpdate);
        if (data.meshRenderersUpdate is not null) HandleMeshRenderablesUpdate(data.meshRenderersUpdate);
        if (data.skinnedMeshRenderersUpdate is not null) HandleSkinnedMeshRenderablesUpdate(data.skinnedMeshRenderersUpdate);
        if (data.lightsUpdate is not null) HandleLightsUpdate(data.lightsUpdate);
        if (data.reflectionProbeSH2Taks is not null)
        {
            if (!data.reflectionProbeSH2Taks.tasks.IsEmpty)
            {
                var tasks = SharedMemoryAccessor.Instance.AccessData(data.reflectionProbeSH2Taks.tasks);
                for (var i = 0; i < tasks.Length; i++)
                {
                    // FrooxEngine hates this one little trick
                    // (it crashes if we don't do anything with this specific task...)
                    ref var reference = ref tasks[i];
                    reference.result = ComputeResult.Failed;
                }
            }
        }
    }

    private void HandleTransformUpdate(TransformsUpdate update)
    {
        if (!update.removals.IsEmpty)
        {
            var removals = SharedMemoryAccessor.Instance.AccessData(update.removals);
            foreach (var remove in removals)
            {
                if (remove < 0) break;
                if (remove >= Nodes.Count) continue;
                var toRemove = Nodes[remove];
                foreach (var c in toRemove.GetChildren()) toRemove.RemoveChild(c);
                toRemove.QueueFree();
                Nodes[remove] = Nodes.Last();
                Nodes.RemoveAt(Nodes.Count - 1);
            }
        }
        while (Nodes.Count < update.targetTransformCount)
        {
            var node = new TransformNode();
            AddChild(node);
            Nodes.Add(node);
        }
        if (!update.parentUpdates.IsEmpty)
        {
            var parentUpdates = SharedMemoryAccessor.Instance.AccessData(update.parentUpdates);
            // i just want to mention i compressed around 25-30 loc down to this
            foreach (var parentUpdate in parentUpdates)
            {
                if (parentUpdate.transformId < 0) break;
                var node = Nodes[parentUpdate.transformId];

                var parent = node.GetParent();
                if (parent is not null)
                    parent.RemoveChild(node);
                Nodes[parentUpdate.newParentId].AddChild(node);
                node.InvokeParentChanged();
            }
            //
        }
        if (!update.poseUpdates.IsEmpty)
        {
            var poseUpdates = SharedMemoryAccessor.Instance.AccessData(update.poseUpdates);
            foreach (var poseUpdate in poseUpdates)
            {
                if (poseUpdate.transformId < 0) break;
                var node = Nodes[poseUpdate.transformId];
                node.Transform = poseUpdate.pose.ToGodot();
            }
        }
    }

    private void HandleLightsUpdate(LightRenderablesUpdate update)
    {
        Lights.HandleAdditionRemoval(update);
        if (update.states.IsEmpty) return;
        var states = SharedMemoryAccessor.Instance.AccessData(update.states);
        foreach (var state in states)
        {
            if (state.renderableIndex < 0) break;
            var light = Lights[state.renderableIndex];
            var type = state.type.ToGodot();
            if (light.Type != type)
            {
                light.InstanceValid = false;
                light.Type = type;
                var newRid = type switch
                {
                    RenderingServer.LightType.Directional => RenderingServer.DirectionalLightCreate(),
                    RenderingServer.LightType.Spot => RenderingServer.SpotLightCreate(),
                    _ => RenderingServer.OmniLightCreate(),
                };
                RenderingServer.InstanceSetBase(light.InstanceRid, newRid);
                if (light.LightRid != new Rid()) RenderingServer.FreeRid(light.LightRid);
                light.LightRid = newRid;
                light.InstanceValid = true;
            }
            var lightRid = light.LightRid;
            //TODO: check for accuracy, some light settings don't exist in godot
            RenderingServer.LightSetColor(lightRid, state.color.ToGodotColor());
            RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.Energy, state.intensity);
            RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.Range, state.range);
            RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.ShadowBias, state.shadowBias);
            RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.ShadowNormalBias, state.shadowNormalBias);
            RenderingServer.LightSetShadow(lightRid, state.shadowType != ShadowType.None); //hard and soft aren't distinguished between here
            //constants copied from here https://github.com/V-Sekai/unidot_importer/blob/main/object_adapter.gd#L5869
            //TODO: light cookies for lights other than spot, how do they work?
            switch (type)
            {
                case RenderingServer.LightType.Directional:
                    {
                        break;
                    }
                case RenderingServer.LightType.Omni:
                    {
                        RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.Attenuation, 1f);
                        break;
                    }
                case RenderingServer.LightType.Spot:
                    {
                        //TODO
                        /*
                        if (light.AssetIndex != state.cookieTextureAssetId)
                        {
                            light.AssetIndex = state.cookieTextureAssetId;
                            RenderingServer.LightSetProjector(lightRid, cookieRid);
                        }
                        */
                        RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.Attenuation, 0.5f);
                        RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.SpotAttenuation, 0.333333333f);
                        RenderingServer.LightSetParam(lightRid, RenderingServer.LightParam.SpotAngle, state.spotAngle * 0.5f);
                        break;
                    }
            }
        }
    }

    private void HandleSkinnedMeshRenderablesUpdate(SkinnedMeshRenderablesUpdate update)
    {
        SkinnedMeshes.HandleAdditionRemoval(update);
        HandleMeshRenderablesUpdateBase(update, SkinnedMeshes);
        //TODO: bounds updates
        if (!update.boneAssignments.IsEmpty)
        {
            var boneAssignments = SharedMemoryAccessor.Instance.AccessData(update.boneAssignments);
            var boneIndices = SharedMemoryAccessor.Instance.AccessData(update.boneTransformIndexes);
            var boneIndex = 0;
            foreach (var boneAssignment in boneAssignments)
            {
                if (boneAssignment.renderableIndex < 0) break;
                var mesh = SkinnedMeshes[boneAssignment.renderableIndex];

                var bones = new int[boneAssignment.boneCount];
                for (var i = 0; i < bones.Length; i++) bones[i] = boneIndices[boneIndex++];

                if (mesh.TrackedBones is not null) foreach (var bone in mesh.TrackedBones) bone.Cleanup();
                mesh.TrackedBones = bones.Select((bone, index) => new SkinnedMeshInstance.Bone(Nodes.ElementAtOrDefault(bone), index, mesh)).ToArray();
                mesh.UpdateAllTransforms();
            }
        }
        if (!update.blendshapeUpdateBatches.IsEmpty)
        {
            var blendshapeUpdateBatches = SharedMemoryAccessor.Instance.AccessData(update.blendshapeUpdateBatches);
            var blendshapeUpdates = SharedMemoryAccessor.Instance.AccessData(update.blendshapeUpdates);
            var updateIndex = 0;
            foreach (var blendshapeUpdateBatch in blendshapeUpdateBatches)
            {
                if (blendshapeUpdateBatch.renderableIndex < 0) break;
                var mesh = SkinnedMeshes[blendshapeUpdateBatch.renderableIndex];
                for (var i = 0; i < blendshapeUpdateBatch.blendshapeUpdateCount; i++)
                {
                    var blend = blendshapeUpdates[updateIndex++];
                    mesh.BlendShapeValues[blend.blendshapeIndex] = blend.weight;
                    //if (mesh.Mesh.BlendShapeCount > blend.blendshapeIndex) RenderingServer.InstanceSetBlendShapeWeight(mesh.InstanceRid, blend.blendshapeIndex, blend.weight);
                }
                mesh.UpdateBlendShapes();
            }
        }
    }

    private void HandleMeshRenderablesUpdate(MeshRenderablesUpdate update)
    {
        Meshes.HandleAdditionRemoval(update);
        HandleMeshRenderablesUpdateBase(update, Meshes);
    }
    private void HandleMeshRenderablesUpdateBase<T>(MeshRenderablesUpdate update, List<T> list) where T : MeshInstance
    {
        if (update.meshStates.IsEmpty) return;
        var meshStates = SharedMemoryAccessor.Instance.AccessData(update.meshStates);
        var materials = SharedMemoryAccessor.Instance.AccessData(update.meshMaterialsAndPropertyBlocks);
        var materialsIndex = 0;
        foreach (var meshState in meshStates)
        {
            if (meshState.renderableIndex < 0) break;
            var mesh = list[meshState.renderableIndex];
            var assetId = meshState.meshAssetId;
            mesh.Mesh = RendererManager.Instance.AssetManager.GetMesh(assetId);
            mesh.ShadowCasting = meshState.shadowCastMode.ToGodot();
            //MotionVectorGenerationMode is ignored, seems unity specific
            //RenderingServer.InstanceSetPivotData(mesh.InstanceRid, 1e-16f * meshState.sortingOrder, true);
            //TODO: sorting order
            //godot has a sorting offset, but this is a float that changes the depth of the fragment
            if (meshState.materialCount >= 0)
            {
                var matArray = new MaterialInstance[meshState.materialCount];
                for (var i = 0; i < meshState.materialCount; i++)
                {
                    var matId = materials[materialsIndex++];
                    var mat = RendererManager.Instance.AssetManager.MaterialManager.Materials.GetValueOrDefault(matId);
                    matArray[i] = mat;
                    //RenderingServer.InstanceSetSurfaceOverrideMaterial(mesh.InstanceRid, i, mat?.MaterialRid ?? new Rid());
                }
                mesh.Materials = matArray;
                if (meshState.materialPropertyBlockCount >= 0)
                {
                    var blockArray = new MaterialPropertyBlockInstance[meshState.materialPropertyBlockCount];
                    for (var i = 0; i < meshState.materialPropertyBlockCount; i++)
                    {
                        var blockId = materials[materialsIndex++];
                        blockArray[i] = RendererManager.Instance.AssetManager.MaterialManager
                            .PropertyBlocks.GetValueOrDefault(blockId);
                    }
                    mesh.PropertyBlocks = blockArray;
                }
                mesh.UpdateMaterials();
            }
        }
    }
}
