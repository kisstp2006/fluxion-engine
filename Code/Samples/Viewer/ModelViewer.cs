// SPDX-License-Identifier: MIT OR Apache-2.0
// A large model to look round, on the monitor or in a headset, shared by the Sponza and Bistro samples. The model is
// read at run time from where its .bat in the repository's Scenes folder downloaded it, or from where an environment
// variable says, as the renderer's tests read it, and lit as its benchmarks light it: the sun with its shadow, the sky,
// the light from everywhere and AgX. Without the model the sample says which .bat to run and exits with code 2.
//
// The play space's origin is seated where the sample says, at a person's eyes, and the camera is its head. On the
// monitor the right mouse button looks round, WASD moves level with the ground toward where the camera looks, Q and E
// go down and up, and Shift is faster. In a headset the same keys move the play space toward where the head looks, the
// right mouse button turns it, and R recentres it on the head. Escape leaves.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Platform;
using Fluxion.Plugins.XR;
using Fluxion.Renderer3D;

namespace Fluxion.Samples.Viewer;

/// <summary>A downloaded model to look round: what it is, how it is found, and where the viewer starts in it.</summary>
public sealed record ViewedModel
{
    private const string ScenesFolderName = "Scenes";

    public required string Name { get; init; }
    /// <summary>The .bat in the repository's <c>Scenes</c> folder that downloads it.</summary>
    public required string Script { get; init; }
    /// <summary>The environment variable naming the model's file, or the folder it is in, ahead of the download.</summary>
    public required string Variable { get; init; }
    /// <summary>The folder under <c>Scenes</c> the file is downloaded into, and the file's name.</summary>
    public required string DownloadFolder { get; init; }
    public required string FileName { get; init; }
    /// <summary>Where the eyes start and what they look toward, in metres.</summary>
    public required Vector3 Eyes { get; init; }
    public required Vector3 LookingAt { get; init; }
    /// <summary>Which way the sunlight goes.</summary>
    public required Vector3 SunWay { get; init; }

    /// <summary>The model's file, where <see cref="Variable"/> names it or its folder, else where <see cref="Script"/>
    /// downloads it; null where it is not there. A variable naming no model is said and passed over.</summary>
    public string? Find()
    {
        if (Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } given)
        {
            if (FileAt(given) is { } named) return named;
            Console.Error.WriteLine($"{Variable} names {given}, where there is no {FileName}, so it is ignored.");
        }
        return ScenesFolder() is { } scenes ? FileAt(Path.Combine(scenes, DownloadFolder)) : null;
    }

    /// <summary>The model's file at <paramref name="place"/>, the file itself or the folder it is in; null where it is
    /// not there.</summary>
    private string? FileAt(string place)
    {
        var file = Directory.Exists(place) ? Path.Combine(place, FileName) : place;
        return File.Exists(file) ? file : null;
    }

    /// <summary>What to do to get it.</summary>
    public string Missing()
    {
        var script = ScenesFolder() is { } scenes ? Path.Combine(scenes, Script) : Path.Combine(ScenesFolderName, Script);
        return $"{Name} is not downloaded: run {script}, or set {Variable} to its {FileName} or the folder it is in.";
    }

    /// <summary>The repository's <c>Scenes</c> folder, the one holding <see cref="Script"/>, found up from the
    /// program's own folder.</summary>
    private string? ScenesFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            var scenes = Path.Combine(folder.FullName, ScenesFolderName);
            if (File.Exists(Path.Combine(scenes, Script))) return scenes;
        }
        return null;
    }
}

/// <summary>Runs a sample: the model found and read, then looked round until Escape.</summary>
public static class ModelViewer
{
    /// <summary>The exit code of a sample whose model is not there.</summary>
    public const int ModelMissing = 2;
    private const string TexturesFolder = "Textures";

    public static int Run(string[] arguments, ViewedModel viewed)
    {
        if (viewed.Find() is not { } file)
        {
            Console.Error.WriteLine(viewed.Missing());
            return ModelMissing;
        }
        // Direct3D 12 unless --backend says otherwise: Direct3D 11 keeps a model's pictures small in an array, which
        // cannot read Bistro's DDS pictures, and a headset takes no Vulkan.
        var options = GameApplicationOptions.FromArguments(arguments, new GameApplicationOptions
        {
            Title = $"{viewed.Name} - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D", "XR"],
            GraphicsBackend = Fluxion.Rhi.Backend.D3D12,
        });
        Console.WriteLine($"Reading {file}");
        // Given back once the renderer has its own, or here when the game never got as far.
        using var model = Read(file);
        using var application = new GameApplication(options);
        Console.WriteLine("Hold the right mouse button to look round. WASD moves, Q and E go down and up, Shift is faster. In a headset the " +
                          "same keys move you and R recentres you on the headset. Escape leaves.");
        application.SetState(new ModelViewerGame(viewed, model));
        application.Run();

        var xr = application.Plugins.Service<XrService>();
        Console.WriteLine($"{application.FrameCount} frames, {(xr.Headset is { } headset ? $"in the headset. {headset.Timing}" : $"on the monitor: {xr.MonitorReason}")}");
        if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
        return 0;
    }

    /// <summary>The model with the pictures it names, found beside it or in a <c>Textures</c> folder there.</summary>
    public static ImportedModel Read(string file)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(file))!;
        return ImportedModel.Read(File.ReadAllBytes(file), new ImportOptions
        {
            Flags = new ImportOptions().Flags | ImportFlags.FetchImages, Fetch = name => Beside(folder, name),
        });
    }

    private static byte[]? Beside(string folder, string name)
    {
        var relative = name.Replace('\\', Path.DirectorySeparatorChar);
        var alone = Path.GetFileName(relative);
        foreach (var candidate in (ReadOnlySpan<string>)[Path.Combine(folder, relative), Path.Combine(folder, TexturesFolder, alone), Path.Combine(folder, alone)])
            if (File.Exists(candidate)) return File.ReadAllBytes(candidate);
        return null;
    }
}

internal static class Look
{
    /// <summary>The sun above the air, as the sky takes it, and the camera's lens, in radians and metres.</summary>
    public const float SunLux = 128_000;
    public const float FieldOfView = 70 * MathF.PI / 180, Near = 0.05f, Far = 1000;
    /// <summary>The benchmarks' grading: a little warmer and more contrasting.</summary>
    public const float Temperature = 0.1f, Contrast = 1.05f;
    /// <summary>How far the view turns for a pixel the mouse moves, in radians, and how near straight up or down it looks.</summary>
    public const float TurnPerPixel = 0.003f, SteepestLook = 1.5f;
    /// <summary>A brisk walk, in metres a second, and how much faster Shift goes.</summary>
    public const float Walk = 3, Faster = 4;
}

/// <summary>The model in a sunlit world, and the seated play space where the sample says, which the keys move.</summary>
public sealed class ModelViewerGame(ViewedModel viewed, ImportedModel model) : GameState
{
    private Entity _origin;

    protected override void OnActivated()
    {
        var graphics = Application.Plugins.Service<Graphics3D>();
        var meshes = ModelMeshes3D.Add(model, graphics.Resources, viewed.Name);
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            var mesh = model.Nodes[node].Mesh;
            if (mesh < 0) continue;
            Matrix4x4.Decompose(Placed(node), out var scale, out var rotation, out var position);
            World.Spawn(new Transform3D { Position = position, Rotation = rotation, Scale = scale }, MeshInstance3D.Of(meshes[mesh]));
        }
        // The renderer has its own of every mesh and picture now, so the model is given back at once.
        model.Dispose();

        World.Spawn(Sky3D.Clear);
        World.Spawn(new Transform3D { Rotation = Transform3D.Facing(viewed.SunWay, Vector3.UnitY) ?? Quaternion.Identity },
            new DirectionalLight3D { Illuminance = Look.SunLux, Body = CelestialBody3D.Sun }, new Shadow3D());
        World.Spawn(new Environment3D { Tonemap = Tonemap3D.AgX, Glow = true, Temperature = Look.Temperature, Contrast = Look.Contrast });
        World.Spawn(new GlobalIllumination3D());

        // The play space's origin, seated, with the head under it: the camera, which the headset moves while it shows
        // the model. Its exposure follows the light, from the sunny street into the shade.
        _origin = World.Spawn(Transform3D.At(viewed.Eyes), new XrOrigin3D { Floor = XrFloor.Seated });
        var head = World.Spawn(new Transform3D(), new XrCamera3D(), Camera3D.Perspective(Look.FieldOfView, Look.Near, Look.Far) with { Jitter = true },
            new Exposure3D());
        head.SetParent(_origin);
        World.AddSystem(new FreeLook(this, head, viewed.LookingAt - viewed.Eyes));
    }

    protected override void ProcessInput()
    {
        var keyboard = Application.Input.Keyboard;
        if (keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (keyboard.JustPressed(Key.R)) _origin.Get<XrOrigin3D>().Value.Recenter = true;
    }

    /// <summary>Where a node is in the model: its place under each of its parents in turn.</summary>
    private Matrix4x4 Placed(int node)
    {
        var placed = model.Nodes[node].LocalMatrix;
        for (var above = model.Nodes[node].Parent; above >= 0; above = model.Nodes[above].Parent) placed *= model.Nodes[above].LocalMatrix;
        return placed;
    }

    /// <summary>The keyboard and mouse moving the play space's origin. The right mouse button turns it, and on the
    /// monitor tilts it too, the pointer locked while the button is held; in a headset the head tilts. WASD moves level
    /// with the ground toward where the head looks, Q and E go down and up, Shift is faster.</summary>
    [RunIn(Phase.Update)]
    internal sealed class FreeLook(ModelViewerGame game, Entity head, Vector3 looking) : GameSystem
    {
        private float _turn = MathF.Atan2(-looking.X, -looking.Z);
        private float _tilt = MathF.Asin(Math.Clamp(Vector3.Normalize(looking).Y, -1, 1));
        private XrTracking3D _tracking = null!;

        protected override void OnAdded() => _tracking = World.ModuleOrAdd<XrTracking3D>();

        protected override void Update()
        {
            var (mouse, keyboard) = (Input.Mouse, Input.Keyboard);
            var turning = mouse.IsDown(MouseButton.Right);
            if (game.Application.Window is { } window && turning != (window.CursorMode == CursorMode.Disabled))
                window.CursorMode = turning ? CursorMode.Disabled : CursorMode.Normal;
            if (turning)
            {
                _turn -= mouse.Delta.X * Look.TurnPerPixel;
                _tilt = Math.Clamp(_tilt - mouse.Delta.Y * Look.TurnPerPixel, -Look.SteepestLook, Look.SteepestLook);
            }

            ref var origin = ref game._origin.Get<Transform3D>().Value;
            // A headset's view is never tilted by the game: the head does that.
            origin.Rotation = Quaternion.CreateFromYawPitchRoll(_turn, _tracking.Running ? 0 : _tilt, 0);
            var seen = Vector3.Transform(-Vector3.UnitZ, origin.Rotation * head.Get<Transform3D>().Value.Rotation);
            var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-seen.X, -seen.Z));
            var level = new Vector3(keyboard.Axis(Key.A, Key.D), 0, keyboard.Axis(Key.W, Key.S));
            if (level != Vector3.Zero) level = Vector3.Normalize(level);
            var speed = keyboard.IsDown(Key.LeftShift) || keyboard.IsDown(Key.RightShift) ? Look.Walk * Look.Faster : Look.Walk;
            var step = Vector3.Transform(level, heading) + Vector3.UnitY * keyboard.Axis(Key.Q, Key.E);
            origin.Position += step * speed * Time.Delta;
        }
    }
}
