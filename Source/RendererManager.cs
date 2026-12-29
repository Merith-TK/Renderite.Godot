using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Renderite.Godot.Source.Helpers;
using Renderite.Shared;
using Renderite.Godot.Source.SharedMemory;
using Cloudtoid.Interprocess;
using System.Text;
using System.Threading;
using System.Diagnostics;

namespace Renderite.Godot.Source;

public partial class RendererManager : Node
{
    public static RendererManager Instance;

    private Bootstrapper _bootstrapper;
    private bool _bootstrapped;

    public SharedMemoryAccessor SharedMemory { get; private set; }
    public MessagingManager PrimaryMessagingManager;
    public MessagingManager BackgroundMessagingManager;

    public Dictionary<int, RenderSpace> Spaces = new();
    public AssetManager AssetManager = new();

    // Skybox application (see MATERIALS.md): host sends
    // skyboxMaterialAssetId on the active non-overlay space; Unity
    // assigns that material to RenderSettings.skybox. Godot needs a
    // sky-shader material, so params are copied into ResoniteSky.
    private WorldEnvironment _worldEnvironment;
    private ShaderMaterial _skyMaterial;
    private MaterialInstance _skySource;
    private readonly Dictionary<int, string> _loggedSpaceStates = new();
    private RendererInitData _initData;
    private bool _initReceived;
    private bool _initFinalized;

    private readonly FrameStartData _frameStartData = new FrameStartData
    {
        performance = new PerformanceState()
    };

    public int LastFrameIndex { get; private set; } = -1;
    private volatile FrameSubmitData _frameData;

    public override void _Ready()
    {
        base._Ready();
        Instance = this;
        _worldEnvironment = GetNodeOrNull<WorldEnvironment>("../WorldEnvironment");
        var args = OS.GetCmdlineArgs();

        GD.Print("Starting...");
        _bootstrapper = new Bootstrapper(() =>
        {
            GD.Print("Quitting because the Resonite process quit.");
            GetTree().CallDeferred("quit");
        });

        var resonitePath = OS.HasFeature("windows")
            ? @"C:\Program Files (x86)\Steam\steamapps\common\Resonite\"
            : System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
                ".local", "share", "Steam", "steamapps", "common", "Resonite");
        var dotnetExecutable = "dotnet";
        var launchResonite = true;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i].ToLower();
            if (arg.Contains("resonitepath"))
            {
                var next = args[i + 1];
                i++;
                resonitePath = next;
            }
            else if (arg.Contains("executable"))
            {
                var next = args[i + 1];
                i++;
                dotnetExecutable = next;
            }
            else if (arg.Contains("noautolaunch"))
            {
                launchResonite = false;
            }
        }

        if (!launchResonite)
        {
            GD.Print(
                $"Resonite auto launch disabled, please run Renderite.Host.dll manually with -shmprefix {_bootstrapper.ShmPrefix}");
            return;
        }

        var resoniteArgs = args.SkipWhile(arg => arg.ToLower() != "--resoniteargs").Skip(1).ToArray().Join(" ");
        _bootstrapper.LaunchResonite(resonitePath, dotnetExecutable, resoniteArgs);
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            GD.Print("Requesting shutdown...");
            PrimaryMessagingManager.SendCommand(new RendererShutdownRequest());
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (!_initFinalized)
        {
            if (!_bootstrapped && _bootstrapper.TryGetQueueConnection(out var queueName, out var queueCapacity))
            {
                GD.Print($"Received queue info, connecting to {queueName} (capacity: {queueCapacity})");
                PrimaryMessagingManager = new MessagingManager(PackerMemoryPool.Instance);
                PrimaryMessagingManager.CommandHandler = HandleRenderCommand;
                PrimaryMessagingManager.FailureHandler = HandleMessagingFailure;
                PrimaryMessagingManager.WarningHandler = GD.Print;
                PrimaryMessagingManager.Connect(queueName + "Primary", isAuthority: false, queueCapacity);
                BackgroundMessagingManager = new MessagingManager(PackerMemoryPool.Instance);
                BackgroundMessagingManager.CommandHandler = HandleRenderCommand;
                BackgroundMessagingManager.FailureHandler = HandleMessagingFailure;
                BackgroundMessagingManager.WarningHandler = GD.Print;
                BackgroundMessagingManager.Connect(queueName + "Background", isAuthority: false, queueCapacity);
                GD.Print("Connected!");
                _bootstrapped = true;
            }

            return;
        }

        _frameStartData.lastFrameIndex = LastFrameIndex;
        _frameStartData.inputs = InputManager.Instance.GetInputState();
        _frameStartData.performance.fps = (float)Performance.GetMonitor(Performance.Monitor.TimeFps);
        //TODO: other performance stats
        PrimaryMessagingManager.SendCommand(_frameStartData);

        while (_frameData == null)
        {
            if (_bootstrapper.ResoniteQuit)
                return;
        } // Maybe don't tight loop here?

        if (_frameData != null)
        {
            HandleFrameUpdate(_frameData);
            PackerMemoryPool.Instance.Return(_frameData);
            _frameData = null;
        }

        //DebugDraw();
    }

    private void HandleFrameUpdate(FrameSubmitData submitData)
    {
        LastFrameIndex = submitData.frameIndex;

        foreach (var id in Spaces.Keys)
        {
            if (submitData.renderSpaces.Any(s => s.id == id))
                continue;

            var spaceToRemove = Spaces[id];
            spaceToRemove.Visible = false;
            spaceToRemove.QueueFree();
            Spaces.Remove(id);
        }

        RenderSpace activeRenderSpace = null;
        foreach (var spaceData in submitData.renderSpaces)
        {
            if (!Spaces.TryGetValue(spaceData.id, out var renderSpace))
            {
                renderSpace = new RenderSpace
                {
                    Id = spaceData.id,
                };
                AddChild(renderSpace);
                Spaces.Add(spaceData.id, renderSpace);
            }

            renderSpace.HandleUpdate(spaceData);
            // Evidence log for the spaces model: one line per state
            // change, not per frame.
            var stateKey = $"{renderSpace.IsActive}/{renderSpace.IsOverlay}/" +
                           $"{renderSpace.IsPrivate}/{renderSpace.SkyboxMaterialAssetId}";
            if (_loggedSpaceStates.GetValueOrDefault(spaceData.id) != stateKey)
            {
                _loggedSpaceStates[spaceData.id] = stateKey;
                GD.Print($"[RenderSpace] id={spaceData.id} active={renderSpace.IsActive} " +
                         $"overlay={renderSpace.IsOverlay} private={renderSpace.IsPrivate} " +
                         $"skyboxMaterial={renderSpace.SkyboxMaterialAssetId}");
            }
            if (renderSpace.IsActive && !renderSpace.IsOverlay)
                activeRenderSpace = activeRenderSpace == null
                    ? renderSpace
                    : throw new Exception("Multiple spaces are set to active");
        }

        if (activeRenderSpace is not null)
        {
            HeadOutputManager.Instance.Handle(submitData, activeRenderSpace);
            // Every active overlay positions against the head
            // output (Unity reference), not the world root, and not
            // just the last one seen.
            foreach (var space in Spaces.Values)
                if (space.IsActive && space.IsOverlay)
                    space.UpdateOverlayPositioning(HeadOutputManager.Instance.GlobalTransform);
            ApplySkybox(activeRenderSpace);
        }

        if (submitData.outputState is not null)
            InputManager.Instance.Handle(submitData.outputState);
    }

    private void ApplySkybox(RenderSpace activeSpace)
    {
        if (_worldEnvironment is null) return;
        var material = activeSpace.SkyboxMaterialAssetId >= 0
            ? AssetManager.MaterialManager.Materials.GetValueOrDefault(activeSpace.SkyboxMaterialAssetId)
            : null;
        if (material == _skySource) return;
        if (_skySource is not null) _skySource.Changed -= RefreshSkyParams;
        _skySource = material;
        if (_skySource is not null) _skySource.Changed += RefreshSkyParams;

        _worldEnvironment.Environment ??= new global::Godot.Environment();
        var env = _worldEnvironment.Environment;
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.Sky ??= new Sky();
        if (_skyMaterial is null)
        {
            _skyMaterial = new ShaderMaterial
            {
                Shader = ResourceLoader.Load<Shader>("res://Resources/Shaders/ResoniteSky.gdshader"),
            };
        }
        env.Sky.SkyMaterial = _skyMaterial;
        GD.Print($"[Skybox] space={activeSpace.Id} materialAsset={activeSpace.SkyboxMaterialAssetId} " +
                 $"shader={material?.Shader?.OriginalName ?? material?.Shader?.Name ?? "none"}");
        RefreshSkyParams();
    }

    private void RefreshSkyParams()
    {
        if (_skyMaterial is null) return;
        var hasPanorama = false;
        if (_skySource is not null)
        {
            foreach (var (name, value) in _skySource.ParamCache)
                _skyMaterial.SetShaderParameter(name, value);
            foreach (var (id, entry) in _skySource._textureCache)
            {
                if (entry is null) continue;
                var propName = MaterialManager.PropertyIdMap[id].ToString();
                if (propName is not ("_MainTex" or "_Tex")) continue;
                var tex = new Texture2Drd { TextureRdRid = entry.Rid };
                _skyMaterial.SetShaderParameter(propName, tex);
                hasPanorama = true;
            }
        }
        _skyMaterial.SetShaderParameter("_HasPanorama", hasPanorama ? 1f : 0f);
    }

    private void HandleRenderCommand(RendererCommand command, int size)
    {
        if (command is KeepAlive) return;

        if (!_initReceived)
        {
            _initData = command as RendererInitData ?? throw new Exception();
            _initReceived = true;

            GD.Print($"Shared memory prefix: {_initData.sharedMemoryPrefix}");
            GD.Print($"Main process PID: {_initData.mainProcessId}");
            GD.Print($"Debug frame pacing: {_initData.debugFramePacing}");
            GD.Print($"Output device: {_initData.outputDevice}");

            // Send some fake data for now
            SharedMemory = new SharedMemoryAccessor(_initData.sharedMemoryPrefix);
            RendererInitResult rendererInitResult = new RendererInitResult
            {
                rendererIdentifier = "Renderite.Godot",
                actualOutputDevice =
                    HeadOutputManager.Instance.IsXR
                        ? HeadOutputDevice.SteamVR
                        : HeadOutputDevice.Screen, // This is a lie, no SteamVR to be found here
                stereoRenderingMode = "MultiPass",
                maxTextureSize = 16384,
                isGPUTexturePOTByteAligned = true,
                supportedTextureFormats = Enum.GetValues<TextureFormat>().Where(i => i.Supported()).ToList()
            };
            PrimaryMessagingManager.SendCommand(rendererInitResult);
        }
        else
        {
            switch (command)
            {
                case RendererInitFinalizeData initFinalize:
                    _initFinalized = true;
                    PackerMemoryPool.Instance.Return(initFinalize);
                    GD.Print("Init finalized!");
                    break;
                case FrameSubmitData submitData:
                    _frameData = submitData;
                    break;
                case FreeSharedMemoryView freeSharedMemoryView:
                    SharedMemory.ReleaseView(freeSharedMemoryView.bufferId);
                    break;
                default:
                    AssetManager.HandleRenderCommand(command);
                    break;
            }
        }
    }

    private void HandleMessagingFailure(Exception ex)
    {
        GD.Print("Exception in messaging system:\n" + ex);
    }

    private void DebugDraw()
    {
        const int textSize = 3;
        foreach (var (spaceIndex, space) in Spaces)
        {
            foreach (var (skinnedMesh, index) in space.SkinnedMeshes.WithIndex())
            {
                DebugDraw3D.DrawText(skinnedMesh.Base.GlobalPosition,
                    $"Space {spaceIndex}\nSkinned Mesh {index}\n{skinnedMesh.Mesh is not null}", textSize);
                foreach (var bone in skinnedMesh.TrackedBones)
                {
                    if (bone.Node is not null)
                        DebugDraw3D.DrawText(bone.Node.GlobalPosition,
                            $"Space {spaceIndex}\nSkinned Mesh {index}\nBone {bone.BoneIndex}", textSize);
                }
            }

            foreach (var (mesh, index) in space.Meshes.WithIndex())
            {
                DebugDraw3D.DrawText(mesh.Base.GlobalPosition,
                    $"Space {spaceIndex}\nMesh {index}\n{mesh.Mesh is not null}", textSize);
            }
        }
    }
}