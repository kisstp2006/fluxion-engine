// SPDX-License-Identifier: MIT OR Apache-2.0
// The 3D renderer: cameras with depth reversed, meshes cut into meshlets, the render graph's order and its sharing of
// targets, and a still world writing nothing; then pictures on every device this machine has, along each path it
// draws: a box where it should be, a wall hiding what is behind it, what is behind the camera never drawn, a picture's
// cut-out, a mesh bent by bones and one by a morph, what a wall hid drawn in the same frame it moves away, the debug
// views, and the two paths drawing the same picture; and models through the Import and Animation plugins, skinned ones
// as their skins stand at rest and as a clip bends them, a morphed one as its weights do, an animator told when its
// model is on screen; shadows without acne or peter-panning; and the fog. A model named by FLUXION_TEST_VRM, where it is set,
// is drawn bent and with an expression. With "bench" it times 100 000 instances instead; with "games FOLDER", every
// model there; with "bistro FOLDER", Lumberyard Bistro's exterior unpacked there, walked through with its meshes'
// levels streamed within the megabytes given after it, as many budgets as are given apart by commas, and its pictures'
// levels within the megabytes given after those; with "memory [backend] [low]", where Bistro's memory goes. With
// "shadows [backend] [low]", the shadows alone, on the first GPU or the low-power one. With "decals [backend]", the
// decals alone; with "toon [backend] [part]", the toon surfaces alone, or one part of them; with "toonbench [backend]",
// the toon passes timed alone; with "particlesbench [backend] [low]", 100 000 particles timed; with "mergebench [backend]", the grid as instances and merged; with "toonlook [backend]", the test avatar drawn as plain MToon draws it, its cameras
// written beside it; with "fog [backend] [low] [part]", the fog alone, on the low-power GPU after "low", or one part of
// it; with "xr [backend] [part]", a headset's eyes alone, or one part of them. With "gi", "scenarios" and "gibench [backend] [low]", the light from everywhere: its rooms, its scenarios, and
// its cost at 1080p. With "windowbench [hall|room]", whole frames in a window of their own. With "xrbench [backend]", both eyes through the simulated headset at the VR preset, timed in Sponza
// and Bistro at a Quest 2's and a Quest 3's eye size. With "quick", every group on the first GPU of each backend along
// its compute path alone; FLUXION_TEST_GROUPS names the groups a run takes (TestRun).
using System.Diagnostics;
using System.Numerics;
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

const uint Width = 256, Height = 192;
var mode = args.Length > 0 ? args[0] : "test";
if (mode == "simplify-bench")
{
    Simplifying.Measure();
    return;
}
SceneRenderer3D.Repeatable = true;
var run = new TestRun(mode);
// The quick tier draws with quickly compiled shaders on Direct3D 11: optimising them takes it minutes.
ShaderLibrary3D.NeverOptimised = run.Quick;
void Check(bool condition, string what) => run.Check(condition, what);

var folder = Path.Combine(Path.GetTempPath(), "fluxion-renderer3d-tests");
Directory.CreateDirectory(folder);
using var files = new GameFiles(folder, Path.Combine(folder, "user"));
if (mode is "rooms" or "shadow-bench")
{
    // The rooms for six hundred frames at 720p, as a game run with --frames 600 draws them; means beside the usual medians.
    Bench.Run(files, args.Length > 1 ? args[1] : null, roomsOnly: true, profileShadows: mode == "shadow-bench");
    return;
}
if (mode == "materials")
{
    MaterialXImport.Run(files, folder, Check);
    SurfaceShaders.Reading(Check);
    var backend = args.Length > 1 ? Enum.Parse<Fluxion.Rhi.Backend>(args[1], true) : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && backend != Fluxion.Rhi.Backend.D3D11;
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } avatar || !File.Exists(avatar))
        throw new InvalidOperationException("Set FLUXION_TEST_VRM to the skin test model.");
    if (!File.Exists(MaterialXSpheres.Python) || !File.Exists(Cycles.Blender))
        throw new InvalidOperationException("The materials suite needs Blender and MaterialX.");
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
    {
        Transparency.Run(gpu, files, path, Check);
        SurfaceShaders.Run(gpu, files, path, Check);
        MaterialXSpheres.Run(gpu, files, path, folder, Check);
        Skin.Run(gpu, files, path, avatar, folder, Check);
        Console.WriteLine($"{backend} {path}: {run.Checks} cumulative materials checks passed");
    }
    return;
}
if (mode == "bench")
{
    Bench.Run(files, args.Length > 1 ? args[1] : null);
    return;
}
if (mode == "cycles")
{
    // The spheres against Cycles alone on the first GPU, each sphere's worst cell said and both pictures saved.
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: Fluxion.Rhi.Backend.D3D12);
    Cycles.Run(gpu, files, GeometryPath3D.Compute, folder, run.Say, report: true);
    return;
}
if (mode == "materialx")
{
    // The OpenPBR spheres against MaterialX and Cycles, each sphere's cells and pictures saved.
    var backend = args.Length > 1 ? Enum.Parse<Fluxion.Rhi.Backend>(args[1], true) : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    MaterialXSpheres.Run(gpu, files, GeometryPath3D.Compute, folder, run.Say, report: true);
    return;
}
if (mode == "transparency")
{
    // What is drawn after the opaque surfaces and what goes under them alone, on the first GPU through Direct3D 12 or
    // the backend named, on each path it has.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        Transparency.Run(gpu, files, path, run.Say);
    return;
}
if (mode == "decals")
{
    // Decals alone, on the first GPU, or the low-power one after "low", through Direct3D 12 or the backend named, on
    // each path it has.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var adapter = args.Length > 2 && args[2] == "low" ? Adapter.LowPower : Adapter.HighPerformance;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend, adapter: adapter);
    Console.WriteLine($"decals on {gpu.Device.Backend} {gpu.Device.Info.Renderer}");
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        Decals.Run(gpu, files, path, run.Say);
    return;
}
if (mode == "fog")
{
    // The fog alone, on the first GPU (the low-power one after "low") through Direct3D 12 or the backend named, on each
    // path it has, or the one part named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var low = args.Length > 2 && args[2] == "low";
    var part = args.Length > (low ? 3 : 2) ? args[low ? 3 : 2] : null;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend, adapter: low ? Adapter.LowPower : Adapter.HighPerformance);
    Console.WriteLine($"fog on {gpu.Device.Backend} {gpu.Device.Info.Renderer}");
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        Fog.Run(gpu, files, path, run.Say, part);
    return;
}
if (mode == "effectmemory")
{
    // The graphics cards' memory a frame of 1080p takes with no effect on, and with each that has textures of its own, on the first GPU
    // through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend);
    OnlyWhileOn.Memory(gpu, files, GeometryPath3D.Compute);
    return;
}
if (mode == "mirrors")
{
    // Flat mirrors alone, on the first GPU through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    Mirrors.Run(gpu, files, GeometryPath3D.Compute, run.Say);
    return;
}
if (mode == "xr")
{
    // A headset's two eyes alone, on the first GPU through Direct3D 12 or the backend named: all of it, or the one part named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    Xr.Run(gpu, files, GeometryPath3D.Compute, run.Say, args.Length > 2 ? args[2] : null);
    return;
}
if (mode == "toon")
{
    // Toon surfaces alone, on the first GPU through Direct3D 12 or the backend named, on each path it has.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
    {
        Toon.Run(gpu, files, path, run.Say, args.Length > 2 ? args[2] : null);
        if (args.Length <= 2 || args[2].Equals("avatar", StringComparison.OrdinalIgnoreCase))
            ToonAvatar.Run(gpu, path, folder, run.Say);
    }
    return;
}
if (mode == "gi")
{
    // The light from everywhere alone, on the first GPU (the low-power one, "low") through Direct3D 12 or the backend
    // named: its field, its rooms, how its probes stand in walls, its reflections, its lightmaps, or all of them.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var part = args.Skip(2).FirstOrDefault(arg => arg != "low");
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend, adapter: args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance);
    var meshPath = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshPath ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
    {
        if (part is null or "letting-go") LettingGo.Fields(gpu, files, path, run.Say);
        if (part is null or "field" && path == GeometryPath3D.Compute)
        {
            FieldComposing.Run(gpu, files, run.Say);
            FieldFollowing.Run(gpu, files, run.Say);
        }
        if (part is null or "rooms") GlobalIllumination.Run(gpu, files, path, folder, run.Say);
        if (part is "walls") GlobalIllumination.SidesOfAWall(gpu, files, path, run.Say);
        if (part is "corners") GlobalIllumination.CornerUnderARoof(gpu, files, path, folder, run.Say);
        if (part is null or "reflections") Reflections.Run(gpu, files, path, folder, run.Say);
        if (part is null or "lightmaps") GlobalIllumination.Lightmapped(gpu, files, path, folder, run.Say);
    }
    return;
}
if (mode == "scenarios")
{
    // The light from everywhere and its reflections in many places and views, on the first GPU (the low-power one,
    // "low") through Direct3D 12 or the backend named: all of them, or one group (views, light, mirrors, robust,
    // scenes), on both geometry paths or the one named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend, adapter: args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance);
    var meshPath = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    var only = args.Skip(2).FirstOrDefault(arg => arg is "views" or "light" or "mirrors" or "robust" or "moving" or "scenes");
    var pathNamed = args.Skip(2).Select(arg => Enum.TryParse<GeometryPath3D>(arg, ignoreCase: true, out var path) ? path : (GeometryPath3D?)null).FirstOrDefault(path => path is not null);
    GeometryPath3D[] paths = pathNamed is { } chosen ? [chosen] : meshPath ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : [GeometryPath3D.Compute];
    foreach (var path in paths)
        GiScenarios.Run(gpu, files, path, folder, run.Say, only);
    return;
}
if (mode == "gibench")
{
    // The light from everywhere timed at 1080p, on the first GPU (the low-power one, "low") through Direct3D 12 or
    // the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        GiBench.Run(gpu, files, path, folder, $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer}), {path}, 1920x1080");
    return;
}
if (mode is "cornersbench" or "shadowsteps")
{
    // A crowd of small triangles, or the shadows of still things drawn anew, without mesh shaders at 1080p, on the first GPU (the low-power one, "low") through Direct3D 12 or the
    // backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance);
    var label = $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer})";
    if (mode == "cornersbench") CornersBench.Run(gpu, files, GeometryPath3D.Compute, label);
    else ShadowSteps.Run(gpu, files, GeometryPath3D.Compute, label);
    return;
}
if (mode == "windowbench")
{
    // Whole frames in a window that does not wait for the screen: of a hall, of a room, or of the one named.
    WindowBench.Run(files, folder, args.Length > 1 ? args[1] : null);
    return;
}
if (mode == "growbench")
{
    // What making and filling the renderer's growing stores costs, on the first GPU through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var part = args.Length > 2 ? args[2] : "stores";
    if (part == "stores") GrowingBench.Stores(gpu, files);
    if (part == "beside") GrowingBench.Beside(gpu, files);
    if (part == "world") GrowingBench.World(gpu, files);
    if (part == "filling") GrowingBench.Filling(gpu);
    if (part == "fields") GrowingBench.Fields(gpu, files);
    return;
}
if (mode == "composebench")
{
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false);
    FieldComposing.Bench(gpu, files);
    return;
}
if (mode == "fieldbench")
{
    // The processor's time over the distance field of a large world a frame, on the first GPU.
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false);
    FieldComposing.Follow(gpu, files);
    return;
}
if (mode == "leftoutbench")
{
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false);
    LeftOutBench.Run(gpu, files);
    return;
}
if (mode == "gatherbench")
{
    // The processor's time over a hundred thousand instances a frame, on the first GPU.
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false);
    GatherBench.Run(gpu, files, "gatherbench");
    return;
}
if (mode == "qualitybench")
{
    // Every quality preset timed at 1080p in Sponza and Bistro, on the first GPU (the low-power one, "low") through
    // Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var lowPower = args.Contains("low");
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: lowPower ? Adapter.LowPower : Adapter.HighPerformance);
    QualityBench.Run(gpu, files, GeometryPath3D.Compute, folder, $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer}), 1920x1080", lowPower, args.Contains("tune"));
    using var process = Process.GetCurrentProcess();
    Console.WriteLine($"qualitybench: the most the process held was {process.PeakWorkingSet64 / MemoryUse.Gigabyte:F2} GB");
    return;
}
if (mode == "xrbench")
{
    // Both eyes timed through the simulated headset at the VR preset in Sponza and Bistro, on the first GPU through
    // Direct3D 12 or the backend named; with "screen", with the screen's light and reflections on over the preset.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    XrBench.Run(gpu, files, GeometryPath3D.Compute, $"{gpu.Device.Backend} {gpu.Device.Info.Renderer}", args.Contains("screen"));
    using var process = Process.GetCurrentProcess();
    Console.WriteLine($"xrbench: the most the process held was {process.PeakWorkingSet64 / MemoryUse.Gigabyte:F2} GB");
    return;
}
if (mode == "toonbench")
{
    // The toon characters' passes timed alone at 1080p, on the first GPU through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        ToonBench.Run(gpu, files, path, $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer}), {path}, 1920x1080");
    return;
}
if (mode == "particlesbench")
{
    // 100 000 particles timed at 1080p, on the first GPU (the low-power one after "low") through Direct3D 12 or the
    // backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var adapter = args.Length > 2 && args[2] == "low" ? Adapter.LowPower : Adapter.HighPerformance;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: adapter);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        ParticlesBench.Run(gpu, files, path, $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer}), {path}, 1920x1080");
    return;
}
if (mode == "mergebench")
{
    // The grid as instances and as merged meshes, on the first GPU through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        Bench.Merged(gpu, files, path, $"{gpu.Device.Backend} ({gpu.Device.Info.Renderer}), {path}, 1920x1080");
    return;
}
if (mode == "toonlook")
{
    // The avatar FLUXION_TEST_VRM names drawn as plain MToon draws it, on the first GPU through Direct3D 12 or the
    // backend named, its cameras written beside its pictures for comparing with another MToon renderer.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(720, 960, software: false, backend: backend);
    ToonAvatar.Look(gpu, folder);
    return;
}
if (mode == "surfaces")
{
    // Custom surface shaders alone: read, then drawn on the first GPU through Direct3D 12 or the backend named, on each
    // path it has.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    Action<bool, string> said = run.Say;
    SurfaceShaders.Reading(said);
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        SurfaceShaders.Run(gpu, files, path, said);
    return;
}
if (mode == "skin")
{
    // The avatar's skin alone, as FLUXION_TEST_VRM names it, on the first GPU through Direct3D 12 or the backend named;
    // its pictures in the tests' folder, for a person to look at.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } avatarFile || !File.Exists(avatarFile))
    {
        Console.WriteLine("skin: FLUXION_TEST_VRM names no model");
        return;
    }
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    var meshShaders = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
        Skin.Run(gpu, files, path, avatarFile, folder, run.Say);
    return;
}
if (mode == "matrix")
{
    // The dark and bright matrix alone on the first GPU, through Direct3D 12 or the backend named, every check said.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
    DarkAndBright.Run(gpu, files, GeometryPath3D.Compute, folder, run.Say);
    return;
}
if (mode == "sky-references")
{
    SkyCycles.PrepareReferences(Width, Height, folder);
    return;
}
if (mode is "shadows" or "sky" or "probes")
{
    // The selected suite on the first GPU, or the low-power one after "low", through Direct3D 12 or the backend named,
    // along each path it draws.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    var adapter = args.Length > 2 && args[2] == "low" ? Adapter.LowPower : Adapter.HighPerformance;
    using var gpu = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend, adapter: adapter);
    Console.WriteLine($"{mode} on {gpu.Device.Backend} {gpu.Device.Info.Renderer}");
    var meshPath = (gpu.Device.Caps.Features & Features.MeshShaders) != 0 && gpu.Device.Backend != Fluxion.Rhi.Backend.D3D11;
    var failed = 0;
    foreach (var path in meshPath ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
    {
        void Report(bool passed, string what)
        {
            failed += passed ? 0 : 1;
            run.Say(passed, what);
        }
        if (mode == "sky") SkyTests.Run(gpu, files, path, folder, Report);
        else if (mode == "probes") SkyTests.Probes(gpu, files, path, folder, Report);
        else Shadows.Run(gpu, files, path, Report);
    }
    Environment.ExitCode = failed;
    return;
}
if (mode == "skybench")
{
    // What the sky costs the first GPU (or the low-power one, "low") at 1080p, through Direct3D 12 or the backend named; of one sky by its name.
    SkyTests.Bench(files, args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12,
        args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance, args.Skip(2).FirstOrDefault(argument => argument != "low"));
    return;
}
if (mode == "games")
{
    Games.Run(files, args[1], folder);
    return;
}
if (mode == "bistro")
{
    Bistro.Run(files, args[1], folder, args.Length > 2 ? [.. args[2].Split(',').Select(int.Parse)] : [Bistro.StatedMegabytes],
        args.Length > 3 ? int.Parse(args[3]) : Bistro.StatedTextureMegabytes);
    return;
}
if (mode == "memory")
{
    // Where Bistro's memory goes as it is read, made for the renderer and drawn, on the first GPU (the low-power one
    // after "low") through Direct3D 12 or the backend named.
    var backend = args.Length > 1 && Enum.TryParse<Fluxion.Rhi.Backend>(args[1], ignoreCase: true, out var named) ? named : Fluxion.Rhi.Backend.D3D12;
    using var gpu = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend, adapter: args.Contains("low") ? Adapter.LowPower : Adapter.HighPerformance);
    MemoryUse.Run(files, Environment.GetEnvironmentVariable("FLUXION_BISTRO") is { Length: > 0 } given ? given : GiScenarios.BistroFolder, gpu);
    return;
}

// ---- Cameras -----------------------------------------------------------------------------------

var remembered = new RememberedShaders(run);
run.Run("cameras", TestRun.NoDevice, "a spot's cone inside the sphere it is binned by", () =>
{
    var random = new Random(1);
    foreach (var angle in (float[])[0.02f, 0.4f, MathF.PI / 4, 1, 1.5f])
    {
        var (tip, way, range) = (new Vector3(3, -2, 1), Vector3.Normalize(new Vector3(1, 2, -3)), 7f);
        var (middle, radius) = LightList.SphereOfCone(tip, way, angle, range);
        var farthest = 0f;
        for (var at = 0; at < 20_000; at++)
        {
            // On the cone's rim, and anywhere in it.
            var off = at % 2 == 0 ? angle : angle * random.NextSingle();
            var beside = Vector3.Transform(Vector3.Normalize(Vector3.Cross(way, Axes.Beside(way))), Quaternion.CreateFromAxisAngle(way, MathF.Tau * random.NextSingle()));
            var lit = tip + (way * MathF.Cos(off) + beside * MathF.Sin(off)) * (at % 2 == 0 ? range : range * random.NextSingle());
            farthest = MathF.Max(farthest, Vector3.Distance(lit, middle));
        }
        Check(farthest <= radius * 1.0001f && farthest >= radius * 0.999f && radius <= range, $"a cone of {angle:0.00}: all it lights is within {farthest:0.000} m of a sphere of {radius:0.000}");
    }
});
run.Run("cameras", TestRun.NoDevice, "cameras with depth reversed, their frusta and their jitter", () =>
{
    var lens = Camera3D.Perspective(MathF.PI / 3, 0.1f, 100);
    var view = CameraView3D.From(lens, Transform3D.At(0, 0, 5), Width, Height, 1);
    Vector4 Clip(Vector3 point) => Vector4.Transform(new Vector4(point, 1), view.ViewProjection);
    var near = Clip(new Vector3(0, 0, 5 - 0.1f));
    var far = Clip(new Vector3(0, 0, 5 - 100));
    Check(MathF.Abs(near.Z / near.W - 1) < 1e-4f && MathF.Abs(far.Z / far.W) < 1e-4f, "depth is one at the near plane and nought at the far one");
    Span<Vector4> planes = stackalloc Vector4[6];
    CameraView3D.Planes(view.PlainViewProjection, planes);
    static bool Inside(ReadOnlySpan<Vector4> planes, Vector3 point)
    {
        foreach (var plane in planes)
            if (Vector3.Dot(new Vector3(plane.X, plane.Y, plane.Z), point) + plane.W < 0) return false;
        return true;
    }
    Check(Inside(planes, Vector3.Zero) && !Inside(planes, new Vector3(0, 0, 10)) && !Inside(planes, new Vector3(50, 0, 0)), "the frustum holds what is in front and not what is behind or beside");
    Check(!Inside(planes, new Vector3(0, 0, 5 - 200)), "nor what is past the far plane");
    var orthographic = CameraView3D.From(Camera3D.Orthographic(4, 0.1f, 50), Transform3D.At(0, 0, 5), Width, Height, 1);
    var edge = Vector4.Transform(new Vector4(0, 2, 0, 1), orthographic.ViewProjection);
    Check(orthographic.Orthographic && MathF.Abs(edge.Y / edge.W - 1) < 1e-4f, "an orthographic camera of size four sees two up from its middle");
    var jittered = CameraView3D.From(Camera3D.Perspective() with { Jitter = true }, Transform3D.At(0, 0, 5), Width, Height, 3);
    var moved = Vector4.Transform(Vector4.UnitW, jittered.ViewProjection) - Vector4.Transform(Vector4.UnitW, jittered.PlainViewProjection);
    Check(jittered.Jitter != Vector2.Zero && MathF.Abs(moved.X / 5 * Width / 2 - jittered.Jitter.X) < 1e-3f, "jitter moves the picture by a part of a pixel");
    Check(MathF.Abs(CameraView3D.Halton(1, 2) - 0.5f) < 1e-6f && MathF.Abs(CameraView3D.Halton(2, 3) - 2f / 3) < 1e-6f, "the Halton sequence");
});

run.Run("xr", TestRun.NoDevice, "an eye's off-axis projection meets its field of view's edges, the window keeps the eye's shape, and the VR preset holds its floor", () =>
{
    Xr.Projection(Check);
    Xr.TheMirrorKeepsItsShape(Check);
    Xr.TheVrPresetHoldsTheFloor(Check);
});

// ---- Meshlets ------------------------------------------------------------------------------------

run.Run("primitives", TestRun.NoDevice, "simple shapes from a scene, one mesh for equal ones, and what handles are told", () => Primitives.Run(Check));
run.Run("shader-names", TestRun.NoDevice, "the numbers the renderer and its shaders share by name", () => SharedNames.Run(Check));
run.Run("shader-names", TestRun.NoDevice, "the shaders a start compiles together", () => StartingShaders.Names(Check));
run.Run("shader-names", TestRun.NoDevice, "every loop of the shaders has an end: a constant, a list's own length or a number that is kept to a most", () => CardLimits.Loops(Check));
run.Run("shader-names", TestRun.NoDevice, "a path of light is ended by chance, however much of it is left", () => CardLimits.Paths(Check));
run.Run("shader-names", TestRun.NoDevice, "what the graphics card is asked for is kept to what it can do", () => CardLimits.Settings(Check));
run.Run("kept-on-disk", TestRun.NoDevice, "pictures compressed once, meshes cut once and their fields made once, kept on disk", () =>
{
    KeptOnDisk.Pictures(Check);
    KeptOnDisk.LevelsMade(Check);
    KeptOnDisk.Meshes(Check);
    KeptOnDisk.Fields(Check);
});
run.Run("triangle-tree", TestRun.NoDevice, "the tree of triangles that rays are followed through", () => PathTracing.Tree(Check));
run.Run("shaders", TestRun.NoDevice, "every pass the renderer embeds compiles", () => SharedNames.Compile(Check));
run.Run("simplifying", TestRun.NoDevice, "meshes made of fewer triangles", () => Simplifying.Run(Check));
run.Run("meshlets", TestRun.NoDevice, "a mesh cut into meshlets and simplified into coarser levels", () =>
{
    var sphere = Mesh3D.Sphere(1, 48, 24);
    // Each triangle by its corners, turned to start at the least, so that it keeps its winding.
    static (uint, uint, uint) Turned(uint a, uint b, uint c) => a <= b && a <= c ? (a, b, c) : b <= c ? (b, c, a) : (c, a, b);
    var meshTriangles = new HashSet<(uint, uint, uint)>();
    for (var at = 0; at < sphere.Indices.Length; at += 3) meshTriangles.Add(Turned(sphere.Indices[at], sphere.Indices[at + 1], sphere.Indices[at + 2]));
    var finestTriangles = new HashSet<(uint, uint, uint)>();
    var (finest, levels, ordered) = (0, 0, true);
    foreach (var meshlet in sphere.Meshlets)
    {
        Check(meshlet.VertexCount <= 64 && meshlet.TriangleCount <= 124 && meshlet.TriangleCount > 0, "a meshlet keeps to 64 vertices and 124 triangles");
        Check(meshlet.ConeCutoff <= 1 && meshlet.Radius > 0, "each meshlet has a sphere and a cone");
        levels = Math.Max(levels, meshlet.Level + 1);
        ordered &= meshlet.LodError <= meshlet.ParentError && (meshlet.Level > 0 || meshlet.LodError == 0);
        if (meshlet.Level != 0) continue;
        finest += meshlet.TriangleCount;
        for (var triangle = 0; triangle < meshlet.TriangleCount; triangle++)
        {
            var word = sphere.MeshletTriangles[meshlet.TriangleOffset + triangle];
            uint Corner(int shift) => sphere.MeshletVertices[meshlet.VertexOffset + (int)(word >> shift & 0xFF)];
            finestTriangles.Add(Turned(Corner(0), Corner(8), Corner(16)));
        }
    }
    Check(finest == sphere.Indices.Length / 3 && finestTriangles.SetEquals(meshTriangles), "the finest meshlets hold every triangle, wound as the mesh winds it");
    Check(levels >= 3 && ordered, $"a ball made in code is simplified into coarser levels, each error no smaller than the one before ({levels} levels)");
});

// ---- MaterialX -----------------------------------------------------------------------------------

// MaterialX documents read into materials, with no GPU.
run.Run("materialx-import", TestRun.NoDevice, "MaterialX documents read into materials", () => MaterialXImport.Run(files, folder, Check));
run.Run("surface-reading", TestRun.NoDevice, "custom surface shaders read", () => SurfaceShaders.Reading(Check));
run.Run("material-files", TestRun.NoDevice, "materials' files read, made from each other and followed", () => MaterialFilesRead.Run(files, Check));

// ---- The render graph --------------------------------------------------------------------------

run.Run("graph", "Direct3D 11 WARP", "the render graph orders its passes and shares their targets", () =>
{
    using var warp = GraphicsDevice.Offscreen(Width, Height);
    var device = warp.Device;
    var graph = new RenderGraph(device);
    var buffer = device.CreateBuffer(BufferKind.Storage, 256, false, "graph test");
    var shared = graph.Import(buffer, "shared");
    var desc = new TextureDesc { Width = 16, Height = 16, Format = Format.Rgba8Unorm, Usage = Usage.RenderTarget | Usage.Sampled };
    var first = graph.Transient(desc, "first");
    var second = graph.Transient(desc, "second");
    var order = new List<string>();
    graph.AddPass("reads the old", _ => order.Add("reads the old")).Reads(shared);
    graph.AddPass("writes", _ => order.Add("writes")).Writes(shared).Draws(second);
    graph.AddPass("reads the new", _ => order.Add("reads the new")).Reads(shared).Reads(second);
    graph.AddPass("first", _ => order.Add("first")).Draws(first);
    graph.AddPass("after first", _ => order.Add("after first")).Reads(first);
    graph.Compile();
    var names = graph.Order.ToList();
    Check(names.IndexOf("reads the old") < names.IndexOf("writes") && names.IndexOf("writes") < names.IndexOf("reads the new"),
          "a pass reads what the passes added before it wrote, and a write waits for the reads added before it");
    Check(names.IndexOf("first") < names.IndexOf("after first"), "a target is drawn before it is read");
    Check(graph.PhysicalTextureCount == 1, "targets whose lives do not meet share one texture");
    graph.Execute();
    Check(order.Count == 5, "every pass runs");
    graph.Dispose();
    device.Destroy(buffer);
});

// ---- A card that stopped ------------------------------------------------------------------------

run.Run("closed-without-card", "Direct3D 12 WARP", "a renderer is let go of though its graphics card stopped", () => ClosedWithoutCard.Run(files, folder, Check));

// ---- Pictures on every device ------------------------------------------------------------------

var hardware = Environment.GetEnvironmentVariable("FLUXION_TEST_GPU") != "0";
var onlySetup = Environment.GetEnvironmentVariable("FLUXION_TEST_ONLY");
var setups = new List<(string Name, Fluxion.Rhi.Backend Backend, Func<GraphicsDevice> Open)>();
// The quick tier leaves out WARP, the low-power GPUs unless one is asked for, and the mesh-shader paths, which the full one takes.
var lowPowerToo = !run.Quick || onlySetup?.Contains(nameof(Adapter.LowPower), StringComparison.OrdinalIgnoreCase) == true;
if (!run.Quick || !hardware) setups.Add(("Direct3D 11 WARP", Fluxion.Rhi.Backend.D3D11, () => GraphicsDevice.Offscreen(Width, Height)));
if (hardware)
{
    foreach (var backend in (Fluxion.Rhi.Backend[])[Fluxion.Rhi.Backend.D3D12, Fluxion.Rhi.Backend.Vulkan, Fluxion.Rhi.Backend.D3D11])
        foreach (var adapter in lowPowerToo ? (Adapter[])[Adapter.HighPerformance, Adapter.LowPower] : [Adapter.HighPerformance])
        {
            var (which, kind) = (backend, adapter);
            setups.Add(($"{which} {kind}", which, () => GraphicsDevice.Offscreen(Width, Height, software: false, backend: which, adapter: kind)));
        }
}
// Rays the graphics card follows itself, where no card here can: Direct3D 12's software device does.
const string RaysInSoftware = "Direct3D 12 WARP";
setups.Add((RaysInSoftware, Fluxion.Rhi.Backend.D3D12, () => GraphicsDevice.Offscreen(Width, Height, backend: Fluxion.Rhi.Backend.D3D12)));
setups.RemoveAll(setup => onlySetup is { Length: > 0 } && !setup.Name.Contains(onlySetup, StringComparison.OrdinalIgnoreCase));
string[] deviceGroups =
[
    "starting", "lighting", "picture-effects", "cuts", "only-while-on", "settings", "looks", "past-the-limits", "mirrors", "lens", "transparency", "surfaces", "moved-corners", "shader-holes", "material-graphs", "picture-passes", "surface-materials", "own-values", "decals", "toon", "spheres", "openpbr", "matrix", "bodies", "fog", "particles", "views", "xr", "sky", "shadows",
    "gi", "gi-scenarios", "path-tracing",
    "cluster-levels", "left-out", "placing", "editor-view", "flat-scenes", "closed-while-opening", "letting-go", "growing", "read-again", "materials-followed", "sides-drawn", "picture-channels", "relief", "soft-edges", "readying", "streamed-levels", "streamed-pictures", "pictures", "models", "avatar", "skin",
];
if (!run.WantsAny(deviceGroups)) setups.Clear();
else if (setups.Count == 0) throw new InvalidOperationException($"no device is named {onlySetup}: nothing would be drawn");
if (setups.Count > 0) remembered.CompileAhead(setups.Select(setup => setup.Backend).ToHashSet());
var testModel = Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is { Length: > 0 } model && File.Exists(model) ? model : null;
var seenRenderers = new HashSet<string>();
foreach (var (name, _, open) in setups)
{
    GraphicsDevice graphics;
    try
    {
        graphics = open();
    }
    catch (Exception failed)
    {
        Console.WriteLine($"{name}: not on this machine ({failed.Message})");
        continue;
    }
    using (graphics)
    {
        var renderer = $"{graphics.Device.Backend} {graphics.Device.Info.Renderer}";
        if (!seenRenderers.Add(renderer))
        {
            Console.WriteLine($"{name}: the same GPU as before, {graphics.Device.Info.Renderer}");
            continue;
        }
        Console.WriteLine($"{name}: {graphics.Device.Info.Renderer}");
        var meshShaders = (graphics.Device.Caps.Features & Features.MeshShaders) != 0 && graphics.Device.Backend != Fluxion.Rhi.Backend.D3D11;
        GeometryPath3D[] paths = meshShaders && !run.Quick ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : [GeometryPath3D.Compute];
        // The spheres, the matrix, the sky and the shadows are for the GPUs; WARP would take minutes over them.
        var software = TestRun.IsInSoftware(graphics);
        byte[]? computePicture = null;
        foreach (var path in paths)
        {
            var place = $"{name}, {path}";
            if (name == RaysInSoftware)
            {
                if (path == GeometryPath3D.Compute)
                    run.Run("path-tracing", place, "rays followed by the graphics card itself meet what the shader's do", () => PathTracing.ByCard(graphics, files, path, Check));
                continue;
            }
            run.Run("starting", place, "a renderer's shaders compiled together as it starts", () => StartingShaders.Run(graphics, files, path, Check));
            run.Run("lighting", place, "light in physical units, binned, toned, exposed and gathered as it should be", () => Lighting.Run(graphics, files, path, Check));
            run.Run("transparency", place, "blended surfaces sorted and weighted, glass, light under surfaces and through a leaf as they should be",
                    () => Transparency.Run(graphics, files, path, Check));
            run.Run("particles", place, "particles moved as their cycle says, drawn added, sorted, soft, lit, shadowed and fogged; sprites, labels and debug lines",
                    () => Particles.Run(graphics, files, path, Check));
            run.Run("views", place, "a second camera's picture on a sprite, a 2D world's on a mesh, and the pointer through the mesh's UVs",
                    () => Views.Run(graphics, files, path, Check));
            run.Run("flat-scenes", place, "a 2D scene in a game that has 3D ones", () => FlatScenes.Run(graphics.Device.Backend, path, Check));
            run.Run("editor-view", place, "any world drawn from outside it, settled, picked and outlined", () => EditorView.Run(graphics, files, path, Check));
            run.Run("closed-while-opening", place, "a renderer let go of while it is made is gone at once and leaves nothing", () => ClosedWhileOpening.Run(graphics, files, path, Check));
            run.Run("xr", place, "two eyes, each from its own place, with its depth, without depth of field, motion blur or a lens, the left mirrored in the window",
                    () => Xr.Run(graphics, files, path, Check));
            run.Run("surfaces", place, "custom surface shaders drawn as their materials and their own numbers say", () => SurfaceShaders.Run(graphics, files, path, Check));
            run.Run("moved-corners", place, "things whose corners a custom surface shader moves", () => MovedCorners.Run(graphics, files, path, Check));
            run.Run("shader-holes", place, "alpha-tested surfaces whose holes a custom surface shader cuts", () => ShaderHoles.Run(graphics, files, path, Check));
            run.Run("material-graphs", place, "materials made of nodes drawn as those made otherwise, and changed while they are", () => DrawnGraphs.Run(graphics, files, path, Check));
            run.Run("picture-passes", place, "passes of the game's own over the picture", () => PicturePassesOver.Run(graphics, files, path, Check));
            run.Run("surface-materials", place, "single surfaces of a mesh given materials", () => SurfacesDressed.Run(graphics, files, path, Check));
            run.Run("own-values", place, "things that have something otherwise than the material they share", () => OwnValues.Run(graphics, files, path, Check));
            run.Run("decals", place, "box and mesh decals laid on every channel, in their order, faded and thousands at once", () => Decals.Run(graphics, files, path, Check));
            run.Run("picture-effects", place, "glow, grading, depth of field, motion blur, SMAA and upscaling as they reckon", () =>
                    PictureEffects.Run(graphics, files, path, Check));
            run.Run("cuts", place, "cuts between cameras that leave no trace, and lenses that stay sharp on a thing", () => CutsBetweenCameras.Run(graphics, files, path, Check));
            run.Run("only-while-on", place, "an effect takes its passes and its textures only while it is on", () => OnlyWhileOn.Run(graphics, files, path, Check));
            run.Run("settings", place, "what the project, a plugin and the game set reaches the renderer and the picture", () => RendererSettings.Run(graphics, files, path, folder, Check));
            run.Run("looks", place, "the sky, the lens, decals, shadows, the meter and the grading as a game sets them", () => Looks.Run(graphics, files, path, folder, Check));
            run.Run("past-the-limits", place, "the nearest of more than a frame has room for, and what the probes are drawn with", () => PastTheLimits.Run(graphics, files, path, Check));
            run.Run("mirrors", place, "flat mirrors show each eye the world mirrored, and nothing where nobody sees them", () => Mirrors.Run(graphics, files, path, Check));
            run.Run("lens", place, "a lens's vignette, grain, aberration, distortion, sharpening and flare as they reckon, and nothing where all are nought",
                    () => LensEffects.Run(graphics, files, path, folder, Check));
            run.Run("toon", place, "toon surfaces stepped, outlined, lined and shadowed as MToon and their extras say", () =>
            {
                Toon.Run(graphics, files, path, Check);
                ToonAvatar.Run(graphics, path, folder, Check);
            });
            if (!software)
            {
                run.Run("spheres", place, $"the material spheres within {Cycles.Tolerance:P0} of Cycles, {Cycles.AreaTolerance:P0} under a rectangle",
                        () => Cycles.Run(graphics, files, path, folder, Check));
                run.Run("openpbr", place, $"the OpenPBR spheres within {MaterialXSpheres.Tolerance:P0} of MaterialX and {MaterialXSpheres.CyclesTolerance:P0} of Cycles",
                        () => MaterialXSpheres.Run(graphics, files, path, folder, Check));
                run.Run("matrix", place, "the dark and bright scenes without NaNs, fireflies, banding, flicker or trails", () => DarkAndBright.Run(graphics, files, path, folder, Check));
                run.Run("bodies", place, "figures keep as much of the light from everywhere from what is round them as rays say", () => Bodies.Run(graphics, files, path, Check));
                run.Run("fog", place, "fog, its volumes and the lights' dust as reckoned in closed form, over glass and toon, without flicker or trails",
                        () => Fog.Run(graphics, files, path, Check));
                run.Run("sky", place, "the sky's lookups, its sun and moon, and the sky drawn as Cycles draws it", () =>
                {
                    SkyPictureTests.Run(graphics, path, folder, Check);
                    SkyTests.Run(graphics, files, path, folder, Check);
                });
                run.Run("shadows", place, "shadows without acne or peter-panning, kept still, scrolled and moving", () => Shadows.Run(graphics, files, path, Check));
                run.Run("gi", place, "the light from everywhere: rooms lit as reckoned and closed ones without leaks, reflections, lightmaps", () =>
                {
                    LettingGo.Fields(graphics, files, path, Check);
                    GlobalIllumination.Run(graphics, files, path, folder, Check);
                    FieldComposing.Run(graphics, files, Check);
                    FieldFollowing.Run(graphics, files, Check);
                    Reflections.Run(graphics, files, path, folder, Check);
                    GlobalIllumination.Lightmapped(graphics, files, path, folder, Check);
                });
                run.Run("gi-scenarios", place, "the light from everywhere and its reflections seen from below, edge on and past the screen, by Cycles, in the dark, Sponza and Bistro",
                        () => GiScenarios.Run(graphics, files, path, folder, Check, null));
            }
            run.Run("path-tracing", place, "light found by following paths as it reckons, and as Cycles finds it", () =>
            {
                PathTracing.Run(graphics, files, path, Check);
                GiScenarios.Traced(graphics, files, path, folder, Check);
            });
            run.Run("cluster-levels", place, "a mesh's levels of detail far and near, no change of level showing", () => ClusterLevels.Run(graphics, files, path, Check));
            run.Run("left-out", place, "what is behind others, too far off or needless left out, and the picture as it was", () => LeftOut.Run(graphics, files, path, Check));
            run.Run("placing", place, "instances placed only where something changed, as if all of them were", () => Placing.Run(graphics, files, path, Check));
            run.Run("letting-go", place, "meshes and pictures let go leave the GPU, their room for others", () => LettingGo.Run(graphics, files, path, Check));
            run.Run("growing", place, "stores that grow beside the frames", () => GrowingStores.Run(graphics, files, path, Check));
            run.Run("read-again", place, "a picture whose file changes while it is drawn", () => PicturesReadAgain.Run(graphics, files, path, Check));
            run.Run("materials-followed", place, "materials changed while they are drawn, and what comes late", () => MaterialsFollowed.Run(graphics, files, path, Check));
            run.Run("sides-drawn", place, "which sides of its triangles a surface shows", () => SidesDrawn.Run(graphics, files, path, Check));
            run.Run("picture-channels", place, "the channels a material's numbers are read from", () => PictureChannels.Run(graphics, files, path, Check));
            run.Run("relief", place, "a height picture's relief looks as deep as it is, hides and shades itself", () => Relief.Run(graphics, files, path, Check));
            run.Run("soft-edges", place, "cut-outs with soft edges are as much there as their alpha says, near and far", () => SoftEdges.Run(graphics, files, path, Check));
            run.Run("readying", place, "a scene's meshes, materials and shaders taken in before it opens", () => Readying.Run(graphics, files, path, Check));
            run.Run("streamed-levels", place, "a mesh's levels streamed a page at a time, within a budget", () => StreamedLevels.Run(graphics, files, path, Check));
            run.Run("streamed-pictures", place, "a picture's levels streamed as finely as the culling saw it, within a budget",
                    () => StreamedPictures.Run(graphics, files, path, Check));
            run.Run("pictures", place, "pictures as they should be", () =>
            {
                var picture = Pictures.Run(graphics, files, path, Check);
                if (computePicture is null) computePicture = picture;
                else Check(Limit.Below(Pictures.Differing(computePicture, picture), Width * Height / 200), "the two paths draw the same picture");
            });
            run.Run("models", place, "models drawn as their skeletons and morphs pose them", () => AnimatedModels.Run(graphics, path, folder, Check));
        }
        if (testModel is null) continue;
        foreach (var path in paths)
        {
            var place = $"{name}, {path}";
            run.Run("avatar", place, "the avatar drawn bent and with an expression",
                    () => Models.Run(graphics, files, path, testModel, Path.Combine(folder, $"avatar-{graphics.Device.Backend}-{path}.png"), Check));
            run.Run("skin", place, "the avatar's skin lit through in a dark room and in sun", () => Skin.Run(graphics, files, path, testModel, folder, Check));
        }
    }
}

// ---- OpenGL and OpenGL ES, which cannot draw it ---------------------------------------------------

run.Run("settings", TestRun.NoDevice, "a project's settings of the 3D renderer read and written back as they were", () => RendererSettings.Kept(Check));

run.Run("opengl", TestRun.NoDevice, "OpenGL and OpenGL ES refuse to draw it", () => OpenGlRefusal.Run(Check));

remembered.Write();
Environment.ExitCode = run.Finish();

/// <summary>A world with a camera, drawn by a renderer of its own.</summary>
sealed class Stage : IDisposable
{
    /// <param name="frameSeconds">Where given, every frame drawn moves the world's clock on by this much, for
    /// exposure to adapt by.</param>
    public Stage(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float? frameSeconds = null)
    {
        Graphics = graphics;
        Resources = new ResourceManager(files);
        _ticking = frameSeconds is not null;
        World = new GameWorld(new FrameTime(frameSeconds));
        Scene = World.ModuleOrAdd<Scene3D>();
        // The geometry's checks read colours as the materials have them; the lighting's set the lit view again.
        Scene.DebugView = DebugView3D.Unlit;
        Deformations = World.ModuleOrAdd<Deformations3D>();
        Renderer = new SceneRenderer3D(graphics, Resources, path) { World = World };
        Camera = World.Spawn(Transform3D.At(0, 0, 5), Camera3D.Perspective(MathF.PI / 3, 0.1f, 200));
    }

    public GraphicsDevice Graphics { get; }
    public ResourceManager Resources { get; }
    public GameWorld World { get; }
    public Scene3D Scene { get; }
    public Deformations3D Deformations { get; }
    public SceneRenderer3D Renderer { get; }
    public Entity Camera { get; }
    public Camera3D Lens => Camera.Get<Camera3D>().Value;

    public Handle<Material> Colour(string name, Vector4 colour) => Resources.Add(name, new Material { Name = name, Color = colour });

    public Handle<Mesh3D> Mesh(string name, Mesh3D mesh) => Resources.Add(name, mesh);

    public Entity Place(Handle<Mesh3D> mesh, Vector3 at, Quaternion? rotation = null, Vector3? scale = null) =>
        World.Spawn(new Transform3D { Position = at, Rotation = rotation ?? Quaternion.Identity, Scale = scale ?? Vector3.One }, MeshInstance3D.Of(mesh));

    private readonly bool _ticking;

    /// <summary>Moves the world's clock on by a frame, where the stage ticks.</summary>
    public void Step()
    {
        if (_ticking) World.Time.Tick();
    }

    public byte[] Draw(int frames = 1)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            Step();
            Graphics.DrawOnly(Renderer);
        }
        return Graphics.ReadPixels();
    }

    /// <summary>Frames into <paramref name="target"/>, a texture of the format the renderer's output asks and of any
    /// size, read back as floats, four a pixel: the last <paramref name="averaged"/> of them averaged.</summary>
    public float[] DrawInto(Texture target, int frames = 1, int averaged = 1)
    {
        var size = Graphics.Device.InfoOf(target);
        var pixels = new float[size.Width * size.Height * 4];
        var read = averaged > 1 ? new float[pixels.Length] : pixels;
        for (var frame = 0; frame < frames; frame++)
        {
            Step();
            Renderer.Render(Graphics, new RenderTarget(default, target, size.Width, size.Height, Color4.Black));
            if (averaged <= 1 || frame < frames - averaged) continue;
            Renderer.ReadLinear(target, read);
            for (var at = 0; at < pixels.Length; at++) pixels[at] += read[at] / averaged;
        }
        if (averaged <= 1) Renderer.ReadLinear(target, pixels);
        return pixels;
    }

    /// <summary>Where <paramref name="point"/> lands on the picture.</summary>
    public (int X, int Y) PixelOf(Vector3 point)
    {
        var view = CameraView3D.From(Lens, Camera.Get<Transform3D>().Value, Graphics.Width, Graphics.Height, 0);
        var clip = Vector4.Transform(new Vector4(point, 1), view.PlainViewProjection);
        return ((int)((clip.X / clip.W + 1) / 2 * Graphics.Width), (int)((1 - clip.Y / clip.W) / 2 * Graphics.Height));
    }

    public void Dispose()
    {
        Renderer.Dispose();
        Resources.Dispose();
    }
}

static class Pictures
{
    private const int Tolerance = 24;
    private static readonly Vector4 Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1), Blue = new(0, 0, 1, 1);

    public static (int R, int G, int B) At(byte[] pixels, uint width, (int X, int Y) at)
    {
        var index = (at.Y * (int)width + at.X) * 4;
        return (pixels[index], pixels[index + 1], pixels[index + 2]);
    }

    public static bool Near((int R, int G, int B) colour, int red, int green, int blue) =>
        Math.Abs(colour.R - red) <= Tolerance && Math.Abs(colour.G - green) <= Tolerance && Math.Abs(colour.B - blue) <= Tolerance;

    public static int Differing(byte[] first, byte[] second)
    {
        var count = 0;
        for (var at = 0; at < first.Length; at += 4)
            if (Math.Abs(first[at] - second[at]) > Tolerance || Math.Abs(first[at + 1] - second[at + 1]) > Tolerance || Math.Abs(first[at + 2] - second[at + 2]) > Tolerance)
                count++;
        return count;
    }

    /// <summary>Whether every level of the depth pyramid holds, in each texel, the farthest of the texels under it in
    /// the level before, a level of odd size folding its last row and column into the texels beside them. The levels
    /// come back eight bits deep, which keeps the farthest the farthest.</summary>
    private static bool PyramidHolds(SceneRenderer3D renderer, out string wrong)
    {
        const int Channels = 4;
        var (width, height, levels) = renderer.PyramidSize;
        var (finerWidth, finerHeight) = ((int)width, (int)height);
        var finer = new byte[finerWidth * finerHeight * Channels];
        renderer.ReadPyramid(0, finer);
        var depths = 0;
        for (uint level = 1; level < levels; level++)
        {
            var (coarserWidth, coarserHeight) = (Math.Max(finerWidth / 2, 1), Math.Max(finerHeight / 2, 1));
            var coarser = new byte[coarserWidth * coarserHeight * Channels];
            renderer.ReadPyramid(level, coarser);
            for (var y = 0; y < coarserHeight; y++)
                for (var x = 0; x < coarserWidth; x++)
                {
                    var right = x == coarserWidth - 1 ? finerWidth - 1 : x * 2 + 1;
                    var bottom = y == coarserHeight - 1 ? finerHeight - 1 : y * 2 + 1;
                    var farthest = byte.MaxValue;
                    for (var row = y * 2; row <= bottom; row++)
                        for (var column = x * 2; column <= right; column++)
                            farthest = Math.Min(farthest, finer[(row * finerWidth + column) * Channels]);
                    var held = coarser[(y * coarserWidth + x) * Channels];
                    if (held > 0) depths++;
                    if (held == farthest) continue;
                    wrong = $"level {level} at ({x}, {y}) holds {held}, not {farthest}";
                    return false;
                }
            (finer, finerWidth, finerHeight) = (coarser, coarserWidth, coarserHeight);
        }
        wrong = $"{levels} levels, {depths} texels nearer than the farthest";
        return depths > 0;
    }

    /// <summary>The background, as the eight-bit picture keeps the default one.</summary>
    private static bool IsBackground((int R, int G, int B) colour) => colour.R < 60 && colour.G < 60 && colour.B < 60;

    /// <summary>Every scene's checks; the first scene's picture, for the paths to be compared.</summary>
    public static byte[] Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        byte[] first;
        using (var stage = new Stage(graphics, files, path))
        {
            var box = stage.Mesh("box", Mesh3D.Box(new Vector3(2), stage.Colour("red", Red)));
            var placed = stage.Place(box, Vector3.Zero);
            first = stage.Draw(2);
            check(Near(At(first, graphics.Width, stage.PixelOf(Vector3.Zero)), 255, 0, 0),
                  $"{path}: a red box in the middle of the picture is red ({At(first, graphics.Width, stage.PixelOf(Vector3.Zero))}, {stage.Renderer.ReadStats()})");
            check(IsBackground(At(first, graphics.Width, (2, 2))), $"{path}: the corner is the background");
            check(PyramidHolds(stage.Renderer, out var wrong), $"{path}: each level of the depth pyramid is the farthest of the one before ({wrong})");
            var stats = stage.Renderer.ReadStats();
            check(stats.InstancesTested == 1 && stats.InstancesSeen == 1 && stats.MeshletsSeen >= 1 && stats.Hidden == 0, $"{path}: the box is tested and seen ({stats})");
            check(stats.FacingAway + stats.MeshletsSeen == stats.MeshletsTested || stats.Triangles > 0, $"{path}: its meshlets are drawn or face away");
            stage.Draw();
            check(stage.Renderer.InstancesWritten == 0, $"{path}: a still world writes nothing");
            placed.Get<Transform3D>().Value.Position = new Vector3(0.5f, 0, 0);
            var movedPicture = stage.Draw();
            check(stage.Renderer.InstancesWritten == 1 && Near(At(movedPicture, graphics.Width, stage.PixelOf(new Vector3(1.3f, 0, 1))), 255, 0, 0),
                  $"{path}: a box moved is written again and drawn where it went");
            // Thirty of two hundred moved at once go over packed, put in place by one scatter pass: each drawn where it
            // went, and still there the frame after, when their last places are settled the same way.
            var blue = stage.Mesh("blue", Mesh3D.Box(new Vector3(0.3f), stage.Colour("blue", Blue)));
            var many = new List<Entity>();
            for (var at = 0; at < 200; at++) many.Add(stage.Place(blue, new Vector3(at - 100, 0, 20)));
            stage.Draw(2);
            static Vector3 Spot(int at) => new(at % 6 * 0.6f - 1.5f, at / 6 * 0.6f - 1.2f, 2);
            for (var at = 0; at < 30; at++) many[at * 6].Get<Transform3D>().Value.Position = Spot(at);
            var scattered = stage.Draw();
            var written = stage.Renderer.InstancesWritten;
            var settled = stage.Draw();
            var drawnThere = true;
            for (var at = 0; at < 30; at++)
            {
                var pixel = stage.PixelOf(Spot(at) + new Vector3(0, 0, 0.15f));
                drawnThere &= Near(At(scattered, graphics.Width, pixel), 0, 0, 255) && Near(At(settled, graphics.Width, pixel), 0, 0, 255);
            }
            check(drawnThere && written == 30, $"{path}: thirty of two hundred moved are written in one pass and drawn where they went ({written} written)");
        }

        using (var stage = new Stage(graphics, files, path))
        {
            var wall = stage.Mesh("wall", Mesh3D.Plane(20, stage.Colour("green", Green)));
            var small = stage.Mesh("small", Mesh3D.Box(new Vector3(0.5f), stage.Colour("blue", Blue)));
            var front = stage.Place(wall, Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
            const int Hidden = 400;
            for (var at = 0; at < Hidden; at++) stage.Place(small, new Vector3(at % 20 - 9.5f, at / 20 % 20 * 0.4f - 4, -3 - at % 7));
            var behind = stage.Place(stage.Mesh("big", Mesh3D.Box(new Vector3(3), stage.Colour("red", Red))), new Vector3(0, 0, -6));
            for (var outside = 0; outside < 50; outside++) stage.Place(small, new Vector3(outside - 25, 0, 20));
            var picture = stage.Draw(3);
            var stats = stage.Renderer.ReadStats();
            check(Near(At(picture, graphics.Width, stage.PixelOf(Vector3.Zero)), 0, 255, 0), $"{path}: the wall is in front");
            check(stats.InstancesTested >= Hidden + 52 && stats.InstancesSeen + stats.InstancesSeenLate <= 4, $"{path}: what the wall hides and what is behind the camera are culled ({stats})");
            front.Get<MeshInstance3D>().Value.Visible = false;
            var opened = stage.Draw();
            check(Near(At(opened, graphics.Width, stage.PixelOf(new Vector3(0, 0, -4.5f))), 255, 0, 0),
                  $"{path}: what the wall hid is drawn in the frame it goes ({stage.Renderer.ReadStats()})");
            check(stage.Renderer.ReadStats().InstancesSeenLate > 0, $"{path}: found by the second phase");
            _ = behind;
        }

        // Two texels, the left white and the right cut out; then turned round by the material's texture transform, which
        // the cut follows as the lit pass does.
        foreach (var turned in (bool[])[false, true])
            using (var stage = new Stage(graphics, files, path))
            {
                var cutOut = stage.Resources.Add("cut-out", new Picture(2, 1, Format.Rgba8UnormSrgb, [[255, 255, 255, 255, 255, 255, 255, 0]])
                {
                    Sampling = PictureSampling.Nearest | PictureSampling.ClampU | PictureSampling.ClampV,
                });
                var material = stage.Resources.Add("masked", new Material
                {
                    Picture = cutOut, AlphaMode = AlphaMode3D.Mask,
                    PictureScale = turned ? new Vector2(-1, 1) : Vector2.One, PictureOffset = turned ? Vector2.UnitX : Vector2.Zero,
                });
                stage.Place(stage.Mesh("card", Mesh3D.Plane(2, material)), Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
                var picture = stage.Draw(2);
                var left = At(picture, graphics.Width, stage.PixelOf(new Vector3(-0.5f, 0, 0)));
                var right = At(picture, graphics.Width, stage.PixelOf(new Vector3(0.5f, 0, 0)));
                var (kept, cut) = turned ? (right, left) : (left, right);
                check(Near(kept, 255, 255, 255) && IsBackground(cut),
                      $"{path}: a picture's cut-out leaves the background{(turned ? " where its texture transform puts it" : "")} ({left}, {right})");
            }

        using (var stage = new Stage(graphics, files, path))
        {
            // A layer cut out everywhere lying exactly on a solid surface, as a model's hidden clothes lie on its body:
            // the shading pass draws both again where the prepass left that depth, and must cut the layer as the
            // prepass did.
            var standing = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
            var hidden = stage.Resources.Add("hidden", new Material { Color = new Vector4(0, 0, 1, 0), AlphaMode = AlphaMode3D.Mask });
            stage.Place(stage.Mesh("surface", Mesh3D.Plane(2, stage.Colour("green", Green))), Vector3.Zero, standing);
            stage.Place(stage.Mesh("layer", Mesh3D.Plane(2, hidden)), Vector3.Zero, standing);
            var under = At(stage.Draw(2), graphics.Width, stage.PixelOf(Vector3.Zero));
            check(Near(under, 0, 255, 0), $"{path}: a cut-out layer lying on a surface leaves the surface showing ({under})");
        }

        using (var stage = new Stage(graphics, files, path))
        {
            var red = stage.Colour("red", Red);
            var plain = Mesh3D.Box(new Vector3(2), red);
            var joints = new ushort[plain.VertexCount * 4];
            var weights = new Vector4[plain.VertexCount];
            MorphDelta3D[] lift = new MorphDelta3D[plain.VertexCount];
            var lifted = 0;
            for (var vertex = 0; vertex < plain.VertexCount; vertex++)
            {
                var top = plain.Positions[vertex].Y > 0;
                joints[vertex * 4] = (ushort)(top ? 1 : 0);
                weights[vertex] = Vector4.UnitX;
                if (top) lift[lifted++] = new MorphDelta3D(vertex, new Vector3(3, 0, 0), Vector3.Zero);
            }
            var skinned = new Mesh3D(plain.Positions, plain.Normals, plain.Uvs, plain.Indices, plain.Surfaces) { Joints = joints, Weights = weights };
            var morphed = new Mesh3D(plain.Positions, plain.Normals, plain.Uvs, plain.Indices, plain.Surfaces) { Morphs = [lift[..lifted]] };
            var bent = stage.Place(stage.Mesh("skinned", skinned), new Vector3(-2.5f, 1.5f, -4));
            var stretched = stage.Place(stage.Mesh("morphed", morphed), new Vector3(-2.5f, -1.5f, -10));
            // Seen first as they were made, so that what bends them comes to things that stand still.
            check(Near(At(stage.Draw(2), graphics.Width, stage.PixelOf(new Vector3(-2.5f, 2.1f, -3))), 255, 0, 0), $"{path}: a box no bone was written for is as it was made");
            var bones = stage.Deformations.Bones(bent.Id, 2);
            (bones[0], bones[1]) = (Matrix4x4.Identity, Matrix4x4.CreateTranslation(3, 0, 0));
            stage.Deformations.MorphWeights(stretched.Id, 1)[0] = 1;
            var picture = stage.Draw(2);
            check(Near(At(picture, graphics.Width, stage.PixelOf(new Vector3(0.5f, 2.1f, -3))), 255, 0, 0), $"{path}: a bone carries the top of a box");
            check(Near(At(picture, graphics.Width, stage.PixelOf(new Vector3(-2.5f, 0.9f, -3))), 255, 0, 0), $"{path}: and leaves the bottom");
            check(IsBackground(At(picture, graphics.Width, stage.PixelOf(new Vector3(-2.5f, 2.1f, -3)))), $"{path}: where the top was is empty");
            check(Near(At(picture, graphics.Width, stage.PixelOf(new Vector3(0.5f, -0.9f, -9))), 255, 0, 0), $"{path}: a morph carries the top of another");
            var stats = stage.Renderer.ReadStats();
            check(stats.OutsideFrustum == 0 && stats.Hidden == 0, $"{path}: a bent mesh's meshlets are bounded where they went ({stats})");
            bent.Get<MeshInstance3D>().Value.Visible = false;
            bones = stage.Deformations.Bones(bent.Id, 2);
            (bones[0], bones[1]) = (Matrix4x4.Identity, Matrix4x4.CreateTranslation(1.5f, 0, 0));
            var without = stage.Draw(2);
            check(stage.Renderer.Scene.SkinJobs.Count == 0, $"{path}: a hidden box is not bent");
            check(IsBackground(At(without, graphics.Width, stage.PixelOf(new Vector3(-0.5f, 2.1f, -3)))), $"{path}: nor drawn");
            bent.Get<MeshInstance3D>().Value.Visible = true;
            var again = stage.Draw(2);
            check(Near(At(again, graphics.Width, stage.PixelOf(new Vector3(-0.5f, 2.1f, -3))), 255, 0, 0)
                  && IsBackground(At(again, graphics.Width, stage.PixelOf(new Vector3(1, 2.1f, -3)))), $"{path}: and shown again it is as its bones were moved meanwhile");
            stage.Deformations.MorphWeights(stretched.Id, 1)[0] = 0;
            var back = stage.Draw();
            check(IsBackground(At(back, graphics.Width, stage.PixelOf(new Vector3(0.5f, -0.9f, -9))))
                  && Near(At(back, graphics.Width, stage.PixelOf(new Vector3(-2.5f, -0.9f, -9))), 255, 0, 0), $"{path}: a morph weighed nought leaves the box as it was");
            stage.Deformations.Remove(bent.Id);
            var straight = stage.Draw();
            check(IsBackground(At(straight, graphics.Width, stage.PixelOf(new Vector3(0.5f, 2.1f, -3))))
                  && Near(At(straight, graphics.Width, stage.PixelOf(new Vector3(-2.5f, 2.1f, -3))), 255, 0, 0), $"{path}: and with its bones taken away a standing box is whole again");
        }

        using (var stage = new Stage(graphics, files, path))
        using (var project = ProjectFile.FromText("""{ "fluxion_project": 2, "rendering_3d": { "quality": "low", "render_scale": 0.75, "most_shadowed_lights": 3 } }"""))
        {
            stage.Renderer.Quality = Quality3D.Low;
            var shadowFilter = stage.Renderer.ShadowFilter;
            stage.Renderer.Quality = Quality3D.High;
            project.Settings<RenderingSettings3D>().ApplyTo(stage.Renderer);
            check(stage.Renderer is { Quality: Quality3D.Low, RenderScale: 0.75f, MostShadowedLights: 3 } && stage.Renderer.ShadowFilter == shadowFilter,
                  $"{path}: a project says how its 3D world is drawn, and what it leaves out is the preset's");
        }

        using (var stage = new Stage(graphics, files, path))
        {
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1.5f, 48, 24, stage.Colour("white", Vector4.One))), Vector3.Zero);
            stage.Scene.DebugView = DebugView3D.Meshlets;
            var picture = stage.Draw(2);
            var colours = new HashSet<(int, int, int)>();
            for (var y = -1f; y <= 1; y += 0.25f)
                for (var x = -1f; x <= 1; x += 0.25f) colours.Add(At(picture, graphics.Width, stage.PixelOf(new Vector3(x, y, 1))));
            check(Limit.Above(colours.Count, 6), $"{path}: the meshlet view gives each meshlet a colour ({colours.Count})");
            stage.Scene.DebugView = DebugView3D.Overdraw;
            var layers = stage.Draw();
            check(!IsBackground(At(layers, graphics.Width, stage.PixelOf(Vector3.Zero))), $"{path}: the overdraw view counts the ball's layers");
            stage.Scene.DebugView = DebugView3D.Culling;
            check(!IsBackground(At(stage.Draw(), graphics.Width, stage.PixelOf(Vector3.Zero))), $"{path}: the culling view shows what was kept");
        }
        return first;
    }
}

/// <summary>Models through the Import, Animation and 3D renderer plugins, as a game has them: a skinned glTF and FBX
/// drawn as their skins stand at rest and as a clip bends them, a morphed one as its weights change, and an animator on
/// a model told whether the model is on screen.</summary>
static class AnimatedModels
{
    private const float QuarterSecond = 0.25f;
    private const string Folder = "models";
    private static readonly (string File, string Uid)[] Models =
    [
        ("animated.glb", "uid://5b1e7c2a-3d4f-4a6b-8c9d-0e1f2a3b4c51"),
        ("animated.fbx", "uid://5b1e7c2a-3d4f-4a6b-8c9d-0e1f2a3b4c52"),
        ("morphs.glb", "uid://5b1e7c2a-3d4f-4a6b-8c9d-0e1f2a3b4c53"),
    ];

    private sealed class Empty : GameState;

    public static void Run(GraphicsDevice graphics, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var project = Path.Combine(folder, "project");
        Directory.CreateDirectory(Path.Combine(project, Folder));
        foreach (var (file, uid) in Models)
        {
            File.Copy(Path.Combine(AppContext.BaseDirectory, Folder, file), Path.Combine(project, Folder, file), overwrite: true);
            File.WriteAllText(Path.Combine(project, Folder, file + ".uid"), uid);
        }
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = project, UserRoot = Path.Combine(project, "user"),
            Plugins = ["Animation", "Renderer3D", "Import"], FixedFrameSeconds = QuarterSecond,
        });
        application.SetState(new Empty());
        var world = application.State!.World;
        world.ModuleOrAdd<Scene3D>().DebugView = DebugView3D.Unlit;
        using var renderer = new SceneRenderer3D(graphics, application.Resources, path) { World = world };
        var camera = world.Spawn(Transform3D.At(0, 0, 5), Camera3D.Perspective(MathF.PI / 3, 0.01f, 100));
        Skinned(application, world, graphics, renderer, camera, Models[0].Uid, $"{path}: the glTF", check);
        Skinned(application, world, graphics, renderer, camera, Models[1].Uid, $"{path}: the FBX", check);
        Morphed(application, world, graphics, renderer, camera, Models[2].Uid, $"{path}: the morphed glTF", check);
    }

    private static void Skinned(GameApplication application, GameWorld world, GraphicsDevice graphics, SceneRenderer3D renderer, Entity camera,
                                string uid, string what, Action<bool, string> check)
    {
        var handle = application.Resources.Load<ModelResource>(AssetId.Parse(uid));
        var model = application.Resources.Get(handle)!;
        var root = ModelScenes.Spawn(world, model, "Character");
        Frame(camera, model.Bounds);
        world.Step();
        var rest = Draw(graphics, renderer);
        var deformations = world.ModuleOrAdd<Deformations3D>();
        var bent = EntitiesWith<ModelSkin3D>(world);
        check(bent.Count > 0 && Limit.Above(Covered(rest), rest.Length / 4 / 200), $"{what} is drawn, skinned ({bent.Count} meshes, {Covered(rest)} pixels)");
        var handed = deformations.Find(bent[0])!.Revision;
        world.Step();
        check(deformations.Find(bent[0])!.Revision == handed, $"{what}: a pose that did not move is handed over once");
        // Drawn as its mesh was made, it should look the same: at rest, a skin bends nothing.
        foreach (var entity in bent) deformations.Remove(entity);
        var unbent = Draw(graphics, renderer);
        check(Limit.Below(Pictures.Differing(rest, unbent), rest.Length / 4 / 200), $"{what}: at rest its skin bends nothing ({Pictures.Differing(rest, unbent)} pixels differ)");
        var library = application.Resources.Get(application.Resources.Load<AnimationLibrary>(model.AnimationsId))!;
        root.Get<AnimationPlayer>().Play(library.Clips.First(clip => clip.Name.EndsWith("Wave", StringComparison.Ordinal)).Name);
        world.Step();
        world.Step();
        var waving = Draw(graphics, renderer);
        check(Limit.Above(Pictures.Differing(rest, waving), rest.Length / 4 / 200), $"{what}: a clip bends it ({Pictures.Differing(rest, waving)} pixels differ)");
        // An animator on the model is on screen while the camera looks at it, and off once it looks away.
        root.Add(Animator.Of(default));
        world.Step();
        check(root.Get<Animator>().Value.Visible && world.ModuleOrAdd<AnimatorWorld>().Viewer == camera.Get<Transform3D>().Value.Position,
              $"{what}: its animator is on screen, seen from the camera");
        camera.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        Draw(graphics, renderer);
        world.Step();
        check(!root.Get<Animator>().Value.Visible, $"{what}: and off screen when the camera looks away");
        camera.Get<Transform3D>().Value.Rotation = Quaternion.Identity;
        root.Despawn();
        world.Step();
        application.Resources.Release(handle);
    }

    private static void Morphed(GameApplication application, GameWorld world, GraphicsDevice graphics, SceneRenderer3D renderer, Entity camera,
                                string uid, string what, Action<bool, string> check)
    {
        var handle = application.Resources.Load<ModelResource>(AssetId.Parse(uid));
        var model = application.Resources.Get(handle)!;
        var root = ModelScenes.Spawn(world, model, "Morphed");
        Frame(camera, model.Bounds);
        world.Step();
        var full = Draw(graphics, renderer);
        var morphed = EntitiesWith<MorphWeights3D>(world);
        check(morphed.Count > 0 && Limit.Above(Covered(full), full.Length / 4 / 200), $"{what} is drawn ({morphed.Count} meshes, {Covered(full)} pixels)");
        // Its morphs start at full weight, as the model has them; at nought, the mesh is as it was made.
        foreach (var entity in morphed) ((Span<float>)world.EntityOf(entity).Get<MorphWeights3D>().Value.Weights).Clear();
        world.Step();
        var none = Draw(graphics, renderer);
        check(Pictures.Differing(full, none) > 0, $"{what}: its weights bend it ({Pictures.Differing(full, none)} pixels differ)");
        root.Despawn();
        world.Step();
        application.Resources.Release(handle);
    }

    /// <summary>The camera back from the model far enough to see all of it, looking along -Z.</summary>
    private static void Frame(Entity camera, Vector4 bounds)
    {
        var reach = Math.Max(bounds.W, 0.01f);
        camera.Get<Transform3D>().Value.Position = new Vector3(bounds.X, bounds.Y, bounds.Z + reach * 2.5f);
        camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, reach / 100, reach * 10);
    }

    private static byte[] Draw(GraphicsDevice graphics, SceneRenderer3D renderer)
    {
        graphics.DrawOnly(renderer);
        return graphics.ReadPixels();
    }

    private static int Covered(byte[] picture)
    {
        var count = 0;
        for (var at = 0; at < picture.Length; at += 4)
            if (picture[at] > 60 || picture[at + 1] > 60 || picture[at + 2] > 60) count++;
        return count;
    }

    private static List<Fluxion.Ecs.EntityId> EntitiesWith<T>(GameWorld world) where T : unmanaged
    {
        var found = new List<Fluxion.Ecs.EntityId>();
        foreach (var chunk in world.Entities.Query<T>()) found.AddRange(chunk.Entities);
        return found;
    }
}

/// <summary>A model through the importer, framed by the camera, its skinned meshes bent as their skins stand at rest
/// and its morphed ones with every morph at once.</summary>
static class Models
{
    /// <summary>What a model put in a world: its bounds, and its skinned and morphed instances.</summary>
    public sealed class Spawned
    {
        public Vector3 Low = new(float.MaxValue), High = new(float.MinValue);
        public readonly List<Vector3> Middles = [];
        public readonly List<(Entity Entity, Matrix4x4[] RestBones)> Skinned = [];
        public readonly List<(Entity Entity, int Count)> Morphed = [];
        /// <summary>The model's meshes, as the resources keep them.</summary>
        public Handle<Mesh3D>[] Meshes = [];
        /// <summary>The instances spawned of them.</summary>
        public readonly List<Entity> Entities = [];
    }

    /// <summary>Every mesh of <paramref name="model"/> in the stage's world where its nodes put it, the skinned ones
    /// bent as their skins stand at rest and the morphed ones with every morph at once.</summary>
    public static void Spawn(Stage stage, ImportedModel model, string name, Spawned into) =>
        Place(stage, model, ModelMeshes3D.Add(model, stage.Resources, name), into);

    /// <summary>As <see cref="Spawn"/>, with the model's meshes kept in the stage's resources already.</summary>
    public static void Place(Stage stage, ImportedModel model, Handle<Mesh3D>[] meshes, Spawned into)
    {
        into.Meshes = meshes;
        var nodes = model.Nodes;
        var globals = new Matrix4x4[nodes.Count];
        for (var node = 0; node < nodes.Count; node++) globals[node] = Global(model, node);
        for (var node = 0; node < nodes.Count; node++)
        {
            if (nodes[node].Mesh < 0) continue;
            var mesh = stage.Resources.Get(meshes[nodes[node].Mesh])!;
            var skin = nodes[node].Skin;
            // A skinned mesh is drawn in its skeleton's space: here the model's own.
            var world = skin >= 0 ? Matrix4x4.Identity : globals[node];
            Matrix4x4.Decompose(world, out var scale, out var rotation, out var translation);
            var entity = stage.World.Spawn(new Transform3D { Position = translation, Rotation = rotation, Scale = scale }, MeshInstance3D.Of(meshes[nodes[node].Mesh]));
            into.Entities.Add(entity);
            if (skin >= 0 && mesh.Skinned)
            {
                var joints = model.Skins[skin].Joints;
                var inverse = model.Skins[skin].InverseBinds;
                var bones = stage.Deformations.Bones(entity.Id, joints.Length);
                for (var joint = 0; joint < joints.Length; joint++) bones[joint] = inverse[joint] * globals[joints[joint]];
                into.Skinned.Add((entity, bones.ToArray()));
            }
            if (mesh.MorphCount > 0)
            {
                stage.Deformations.MorphWeights(entity.Id, mesh.MorphCount).Fill(1);
                into.Morphed.Add((entity, mesh.MorphCount));
            }
            var bounds = mesh.Bounds;
            var middle = Vector3.Transform(new Vector3(bounds.X, bounds.Y, bounds.Z), world);
            into.Middles.Add(middle);
            into.Low = Vector3.Min(into.Low, middle - new Vector3(bounds.W));
            into.High = Vector3.Max(into.High, middle + new Vector3(bounds.W));
        }
    }

    /// <summary>The camera back from the middle of <paramref name="spawned"/> far enough to see all of it; of a scene
    /// of many instances, all but the farthest twentieth on each side, which would leave the rest a speck.</summary>
    public static float Frame(Stage stage, Spawned spawned)
    {
        const int Many = 20;
        var (low, high) = (spawned.Low, spawned.High);
        if (spawned.Middles.Count >= Many)
        {
            var count = spawned.Middles.Count;
            float[] xs = [.. spawned.Middles.Select(middle => middle.X)], ys = [.. spawned.Middles.Select(middle => middle.Y)],
                zs = [.. spawned.Middles.Select(middle => middle.Z)];
            Array.Sort(xs);
            Array.Sort(ys);
            Array.Sort(zs);
            low = new Vector3(xs[count / Many], ys[count / Many], zs[count / Many]);
            high = new Vector3(xs[count - 1 - count / Many], ys[count - 1 - count / Many], zs[count - 1 - count / Many]);
        }
        var centre = (low + high) / 2;
        var reach = Math.Max((high - low).Length() / 2, 0.01f);
        stage.Camera.Get<Transform3D>().Value.Position = centre + new Vector3(0, 0, reach * 1.6f);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, reach / 1000, reach * 4);
        return reach;
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string file, string capture, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        using var model = ImportedModel.Read(File.ReadAllBytes(file));
        var spawned = new Spawned();
        Spawn(stage, model, "avatar", spawned);
        var (skinned, morphed) = (spawned.Skinned, spawned.Morphed);
        check(skinned.Count > 0 && morphed.Count > 0, "the avatar has skinned and morphed meshes");
        var reach = Frame(stage, spawned);
        var picture = stage.Draw(3);
        graphics.SaveCapture(capture);
        var drawn = 0;
        for (var at = 0; at < picture.Length; at += 4)
            if (picture[at] > 60 || picture[at + 1] > 60 || picture[at + 2] > 60) drawn++;
        var stats = stage.Renderer.ReadStats();
        check(Limit.Above(drawn, picture.Length / 4 / 100) && stats.Overflow == 0, $"{path}: the avatar covers the picture ({drawn} pixels, {stats})");
        // Every bone a fifth of the model across to the right: the figure goes with them, and with it its bounds.
        var shift = Matrix4x4.CreateTranslation(reach * 0.4f, 0, 0);
        foreach (var (entity, rest) in skinned)
        {
            var bones = stage.Deformations.Bones(entity.Id, rest.Length);
            for (var joint = 0; joint < rest.Length; joint++) bones[joint] = rest[joint] * shift;
        }
        var moved = stage.Draw();
        check(Limit.Above(Middle(moved, graphics.Width) - Middle(picture, graphics.Width), graphics.Width / 20f), $"{path}: bones carry the avatar ({Middle(picture, graphics.Width)} to {Middle(moved, graphics.Width)})");
        foreach (var (entity, rest) in skinned) rest.CopyTo(stage.Deformations.Bones(entity.Id, rest.Length));
        foreach (var (entity, count) in morphed) stage.Deformations.MorphWeights(entity.Id, count).Clear();
        var plain = stage.Draw();
        graphics.SaveCapture(capture.Replace(".png", "-plain.png"));
        check(Pictures.Differing(picture, plain) > 0, $"{path}: the morphs change the face");
    }

    /// <summary>The average across of the pixels that are not the background.</summary>
    private static float Middle(byte[] picture, uint width)
    {
        double sum = 0;
        var count = 0;
        for (var at = 0; at < picture.Length; at += 4)
        {
            if (picture[at] <= 60 && picture[at + 1] <= 60 && picture[at + 2] <= 60) continue;
            sum += at / 4 % width;
            count++;
        }
        return count == 0 ? 0 : (float)(sum / count);
    }

    /// <summary>Where a node of <paramref name="model"/> stands in the model's own space.</summary>
    public static Matrix4x4 Global(ImportedModel model, int node)
    {
        var matrix = model.Nodes[node].LocalMatrix;
        for (var above = model.Nodes[node].Parent; above >= 0; above = model.Nodes[above].Parent) matrix *= model.Nodes[above].LocalMatrix;
        return matrix;
    }
}

/// <summary>Two scenes, timed along each path: 100 000 instances of a box and a ball in a grid, the camera inside it,
/// still and with a hundredth of them moving; and the rooms bench, twelve rooms a side, each with a floor, walls with
/// doorways, forty crates, five shelves, a dense turning ball and a hundred little things, walked through by the
/// camera. Each says the GPU's time over culling, the prepass and the depth pyramid, and the CPU's over
/// the renderer's frame.</summary>
static class Bench
{
    private const int Side = 100, Layers = 10, Warmup = 20, Timed = 200;
    /// <summary>The frames each pass's time is the median of, after the frames let settle first.</summary>
    private const int PassesSettling = 4, PassesTimed = 31;
    /// <summary>The frames drawn back to back for each timed one, its last: the GPU kept busy, so its clock is up as a
    /// game's would be, not dropping while a frame is read back.</summary>
    private const int PassesBackToBack = 12;
    private const int Rooms = 12, CratesPerRoom = 40, ShelvesPerRoom = 5, BitsPerRoom = 100;
    private const float Room = 8, WallHeight = 3, WallThickness = 0.2f, Doorway = 1.4f, FramesPerSecond = 60;
    /// <summary>The lit rooms' lamp in each room and how far it reaches, and their sun, in lux.</summary>
    private const float LampReach = 6, LampBelowCeiling = 0.3f, SunLux = 20_000;

    public static void Run(GameFiles files, string? only, bool roomsOnly = false, bool profileShadows = false)
    {
        foreach (var (name, backend, adapter) in (ReadOnlySpan<(string, Fluxion.Rhi.Backend, Adapter)>)
                 [("Direct3D 12", Fluxion.Rhi.Backend.D3D12, Adapter.HighPerformance), ("Vulkan", Fluxion.Rhi.Backend.Vulkan, Adapter.HighPerformance),
                  ("Direct3D 11", Fluxion.Rhi.Backend.D3D11, Adapter.HighPerformance), ("Direct3D 12 low power", Fluxion.Rhi.Backend.D3D12, Adapter.LowPower),
                  ("Vulkan low power", Fluxion.Rhi.Backend.Vulkan, Adapter.LowPower)])
        {
            if (roomsOnly && adapter != Adapter.HighPerformance) continue;
            if (only is not null && !name.Contains(only, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var (width, height) in (ReadOnlySpan<(uint, uint)>)[(1920, 1080), (1280, 720)])
            {
                if (roomsOnly && !profileShadows && height != 720) continue;
                GraphicsDevice graphics;
                try
                {
                    graphics = GraphicsDevice.Offscreen(width, height, software: false, backend: backend, adapter: adapter);
                }
                catch (Exception failed)
                {
                    Console.WriteLine($"{name}: {failed.Message}");
                    break;
                }
                using (graphics)
                {
                    var meshShaders = (graphics.Device.Caps.Features & Features.MeshShaders) != 0 && backend != Fluxion.Rhi.Backend.D3D11;
                    foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
                    {
                        var label = $"{name} ({graphics.Device.Info.Renderer}), {path}, {width}x{height}";
                        // The grid is the bench of the budget, at 1080p; the rooms are timed at both.
                        if (!roomsOnly && height == 1080) Grid(graphics, files, path, label);
                        if (!roomsOnly && height == 1080) MaterialsBench.Run(graphics, files, path, label);
                        if (!roomsOnly && height == 1080) ToonBench.Run(graphics, files, path, label);
                        if (!roomsOnly) StressRooms(graphics, files, path, label, lit: false);
                        var litFrame = StressRooms(graphics, files, path, label, lit: true, sixHundredFrames: roomsOnly);
                        if (!roomsOnly || profileShadows) StressRooms(graphics, files, path, label, lit: true, shadowed: true, litFrame, sixHundredFrames: roomsOnly);
                    }
                }
            }
        }
    }

    /// <summary>What merging meshes would save: the grid's 100 000 boxes and balls as an instance each, and the same
    /// as a thousand meshes of a hundred, ten by ten. The GPU's time over culling, the prepass and the pyramid, and the
    /// CPU's over the renderer's frame, the median.</summary>
    public static void Merged(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        const int Block = 10;
        foreach (var merged in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = new Stage(graphics, files, path);
            var (boxLook, ballLook) = (stage.Colour("box", new Vector4(0.8f, 0.3f, 0.2f, 1)), stage.Colour("ball", new Vector4(0.2f, 0.5f, 0.8f, 1)));
            var (boxShape, ballShape) = (Mesh3D.Box(new Vector3(0.8f), boxLook), Mesh3D.Sphere(0.5f, 24, 12, ballLook));
            Vector3 At(int column, int row, int layer) => new(column * 2 - Side, layer * 2 - 4, -row * 2);
            bool Boxed(int column, int row, int layer) => (row + column + layer) % 2 == 0;
            if (!merged)
            {
                var (box, ball) = (stage.Mesh("box", boxShape), stage.Mesh("ball", ballShape));
                for (var layer = 0; layer < Layers; layer++)
                    for (var row = 0; row < Side; row++)
                        for (var column = 0; column < Side; column++)
                            stage.Place(Boxed(column, row, layer) ? box : ball, At(column, row, layer));
            }
            else
            {
                // Two blocks are enough: which shape comes first follows the block's corner.
                var blocks = new Handle<Mesh3D>[2];
                for (var first = 0; first < 2; first++)
                {
                    var parts = new List<(Mesh3D Shape, Vector3 At)>(Block * Block);
                    for (var row = 0; row < Block; row++)
                        for (var column = 0; column < Block; column++)
                            parts.Add(((row + column + first) % 2 == 0 ? boxShape : ballShape, At(column, row, 0) - At(0, 0, 0)));
                    blocks[first] = stage.Mesh($"block {first}", Merge(parts, boxLook, ballLook));
                }
                for (var layer = 0; layer < Layers; layer++)
                    for (var row = 0; row < Side; row += Block)
                        for (var column = 0; column < Side; column += Block)
                            stage.Place(blocks[Boxed(column, row, layer) ? 0 : 1], At(column, row, layer));
            }
            stage.Camera.Get<Transform3D>().Value = new Transform3D { Position = new Vector3(0, 2, 10) };
            stage.Draw(Warmup);
            var (cpu, gpu, frame) = Measure(stage, _ => { });
            var stats = stage.Renderer.ReadStats();
            Console.WriteLine($"{label}, grid of 100 000 {(merged ? "merged into 1000" : "instances")}: culling, prepass and pyramid {gpu:F3} ms, " +
                              $"frame {frame:F3} ms on the GPU, the CPU {cpu:F3} ms; {Drawn(stats)}");
        }
    }

    /// <summary>Meshes put together into one, each moved by its offset, its triangles in one surface a material.</summary>
    private static Mesh3D Merge(List<(Mesh3D Shape, Vector3 At)> parts, params Handle<Material>[] looks)
    {
        var (positions, normals, uvs) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>());
        var indices = new List<uint>();
        var surfaces = new List<MeshSurface3D>();
        foreach (var look in looks)
        {
            var first = indices.Count;
            foreach (var (shape, at) in parts)
                foreach (var surface in shape.Surfaces)
                {
                    if (surface.Material != look) continue;
                    var offset = (uint)positions.Count;
                    positions.AddRange(shape.Positions.Select(position => position + at));
                    normals.AddRange(shape.Normals);
                    uvs.AddRange(shape.Uvs);
                    for (var index = surface.FirstIndex; index < surface.FirstIndex + surface.IndexCount; index++) indices.Add(shape.Indices[index] + offset);
                }
            if (indices.Count > first) surfaces.Add(new MeshSurface3D(first, indices.Count - first, look));
        }
        return new Mesh3D([.. positions], [.. normals], [.. uvs], [.. indices], [.. surfaces]);
    }

    private static void Grid(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        using var stage = new Stage(graphics, files, path);
        var box = stage.Mesh("box", Mesh3D.Box(new Vector3(0.8f), stage.Colour("box", new Vector4(0.8f, 0.3f, 0.2f, 1))));
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.5f, 24, 12, stage.Colour("ball", new Vector4(0.2f, 0.5f, 0.8f, 1))));
        var placed = new List<Entity>(Side * Side * Layers);
        for (var layer = 0; layer < Layers; layer++)
            for (var row = 0; row < Side; row++)
                for (var column = 0; column < Side; column++)
                    placed.Add(stage.Place((row + column + layer) % 2 == 0 ? box : ball, new Vector3(column * 2 - Side, layer * 2 - 4, -row * 2)));
        stage.Camera.Get<Transform3D>().Value = new Transform3D { Position = new Vector3(0, 2, 10) };
        stage.Draw(Warmup);
        var (cpu, gpu, _) = Measure(stage, _ => { });
        var stats = stage.Renderer.ReadStats();
        var (cpuMoving, gpuMoving, _) = Measure(stage, frame =>
        {
            // A hundredth of them, a different hundredth each frame, up or down a little.
            for (var at = frame % 100; at < placed.Count; at += 100)
                placed[at].Get<Transform3D>().Value.Position.Y += frame % 2 == 0 ? 0.01f : -0.01f;
        });
        Console.WriteLine($"{label}, grid of 100 000: culling, prepass and pyramid {gpu:F3} ms on the GPU ({gpuMoving:F3} ms moving); " +
                          $"the CPU {cpu:F3} ms still, {cpuMoving:F3} ms with 1000 moving; {Drawn(stats)}");
        Passes(stage);
    }

    /// <summary>The rooms bench's rooms, walked through along the middle row: drawn as geometry alone, or lit by a
    /// lamp in each room and the sun as a game would leave the renderer, with AgX, metered and local exposure and
    /// temporal antialiasing; the sun casting its shadow where <paramref name="shadowed"/> says, its atlas and filter
    /// <c>Shadow3D</c>'s defaults, and what that adds to <paramref name="litFrame"/>, the same walk's frame lit alone.
    /// The GPU's frame, the median.</summary>
    private static double StressRooms(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label, bool lit, bool shadowed = false,
                                      double litFrame = 0, bool sixHundredFrames = false)
    {
        using var stage = new Stage(graphics, files, path);
        if (lit)
        {
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn(new Environment3D());
            var sun = stage.World.Spawn(Transform3D.At(0, 0, 0) with { Rotation = Quaternion.CreateFromYawPitchRoll(0.6f, -0.9f, 0) },
                new DirectionalLight3D { Illuminance = SunLux });
            if (shadowed) sun.Add(new Shadow3D());
            stage.Camera.Add(new Exposure3D());
        }
        var random = new Random(0x5713E55);
        float Between(float low, float high) => low + random.NextSingle() * (high - low);
        Handle<Material> Hex(string name, uint colour) =>
            stage.Colour(name, new Vector4((colour >> 16 & 0xFF) / 255f, (colour >> 8 & 0xFF) / 255f, (colour & 0xFF) / 255f, 1));
        var (floor, wall, crate, shelf) = (Hex("floor", 0x6B6F75), Hex("wall", 0xC9C2B5), Hex("crate", 0x9C6B3E), Hex("shelf", 0x3E4A57));
        Handle<Material>[] bits = [Hex("bit 0", 0xE0C341), Hex("bit 1", 0x41A0E0), Hex("bit 2", 0x6CC46C)];
        var (floors, walls, crates, shelves) = (stage.Mesh("floor", Mesh3D.Box(Vector3.One, floor)), stage.Mesh("wall", Mesh3D.Box(Vector3.One, wall)),
            stage.Mesh("crate", Mesh3D.Box(Vector3.One, crate)), stage.Mesh("shelf", Mesh3D.Box(Vector3.One, shelf)));
        Handle<Mesh3D>[] bitMeshes = [.. bits.Select((look, index) => stage.Mesh($"bit {index}", Mesh3D.Box(Vector3.One, look)))];
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.6f, 96, 48, Hex("ball", 0xD94F4F)));
        var balls = new List<Entity>(Rooms * Rooms);
        for (var roomX = 0; roomX < Rooms; roomX++)
            for (var roomZ = 0; roomZ < Rooms; roomZ++)
            {
                var (x, z) = (roomX * Room, roomZ * Room);
                stage.Place(floors, new Vector3(x + Room / 2, -0.1f, z + Room / 2), scale: new Vector3(Room, 0.2f, Room));
                var half = (Room - Doorway) / 2;
                foreach (var alongX in (ReadOnlySpan<bool>)[true, false])
                    for (var side = 0; side < 2; side++)
                    {
                        var offset = side == 0 ? half / 2 : Room - half / 2;
                        stage.Place(walls, alongX ? new Vector3(x + offset, WallHeight / 2, z) : new Vector3(x, WallHeight / 2, z + offset),
                                    scale: alongX ? new Vector3(half, WallHeight, WallThickness) : new Vector3(WallThickness, WallHeight, half));
                    }
                for (var at = 0; at < CratesPerRoom; at++)
                {
                    var size = Between(0.25f, 0.6f);
                    stage.Place(crates, new Vector3(x + Between(0.6f, Room - 0.6f), size / 2, z + Between(0.6f, Room - 0.6f)), scale: new Vector3(size));
                }
                for (var at = 0; at < ShelvesPerRoom; at++)
                    stage.Place(shelves, new Vector3(x + 0.6f + at * 1.6f, 1, z + Room - 0.5f), scale: new Vector3(1.2f, 2, 0.4f));
                balls.Add(stage.Place(ball, new Vector3(x + Room / 2, 0.8f, z + Room / 2)));
                if (lit) stage.World.Spawn(Transform3D.At(x + Room / 2, WallHeight - LampBelowCeiling, z + Room / 2), new PointLight3D { Range = LampReach });
                for (var at = 0; at < BitsPerRoom; at++)
                {
                    var size = Between(0.03f, 0.08f);
                    var height = at % 2 == 0 ? size / 2 : Between(0.3f, 1.9f);
                    stage.Place(bitMeshes[at % bitMeshes.Length], new Vector3(x + Between(0.3f, Room - 0.3f), height, z + Between(0.3f, Room - 0.3f)), scale: new Vector3(size));
                }
            }
        // FLUXION_BENCH_DECALS: that many decals on the floors along the walk.
        if (int.TryParse(System.Environment.GetEnvironmentVariable("FLUXION_BENCH_DECALS"), out var decalCount)) Decals.LayForBench(stage, decalCount, Rooms, Room);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(70 * MathF.PI / 180, 0.1f, 400) with { Jitter = lit };
        var walked = 0;
        void Walk()
        {
            // Along the middle row, turning to look down the rooms on each side, a frame's worth a frame.
            var seconds = ++walked / FramesPerSecond;
            ref var eye = ref stage.Camera.Get<Transform3D>().Value;
            eye.Position = new Vector3(seconds * 2 % (Rooms * Room - 2) + 1, 1.7f, MathF.Floor(Rooms / 2f) * Room + Room / 2);
            var turn = seconds * 0.6f;
            eye.LookAt(eye.Position + new Vector3(MathF.Cos(turn), -0.05f, MathF.Sin(turn)), Vector3.UnitY);
            foreach (var spun in balls) spun.Get<Transform3D>().Value.RotateY(0.5f / FramesPerSecond);
        }
        for (var frame = 0; frame < (sixHundredFrames ? 10 : Warmup); frame++)
        {
            Walk();
            stage.Draw();
        }
        var (cpu, gpu, whole) = Measure(stage, _ => Walk(), sixHundredFrames);
        var stats = stage.Renderer.ReadStats();
        var lighting = shadowed ? "-shadowed" : lit ? "-lit" : "";
        graphics.SaveCapture(Path.Combine(Path.GetTempPath(), "fluxion-renderer3d-tests", $"rooms{lighting}-{graphics.Device.Backend}-{path}-{graphics.Height}.png"));
        if (shadowed)
        {
            var drawn = stage.Renderer.ShadowStatistics;
            Console.WriteLine($"{label}, the rooms bench lit and shadowed: the frame {whole:F3} ms on the GPU, the shadows {whole - litFrame:F3} ms " +
                $"of it, their passes and their reading; the CPU {cpu:F3} ms; {drawn.Views} shadow views, {drawn.MoverPieces} pieces of moving casters");
        }
        else if (lit)
            Console.WriteLine($"{label}, the rooms bench lit: the frame {whole:F3} ms on the GPU, culling, prepass and pyramid {gpu:F3} ms of it; the CPU {cpu:F3} ms");
        else
            Console.WriteLine($"{label}, the rooms bench: culling, prepass and pyramid {gpu:F3} ms on the GPU; the CPU {cpu:F3} ms; {Drawn(stats)}");
        Passes(stage);
        return whole;
    }

    private static string Drawn(in Renderer3DStats stats) =>
        $"{stats.InstancesSeen + stats.InstancesSeenLate} instances and {stats.MeshletsSeen} meshlets of {stats.Instances} drawn, {stats.Triangles} triangles " +
        $"(the compute path's count), {stats.TooSmall} meshlets too small, {stats.Hidden} hidden, overflow {stats.Overflow}";

    /// <summary>The medians of the CPU's time over the renderer's frame, the GPU's over culling, the prepass and the
    /// pyramid, and the GPU's over the whole frame, each frame read back: the GPU done before the next begins, so the
    /// CPU's time has none of its waiting for the GPU.</summary>
    private static (double CpuMilliseconds, double GpuMilliseconds, double FrameMilliseconds) Measure(Stage stage, Action<int> move, bool sixHundredFrames = false)
    {
        var frames = sixHundredFrames ? 590 : Timed;
        var cpu = new List<double>(frames);
        var gpu = new List<double>(frames);
        var whole = new List<double>(frames);
        for (var frame = 0; frame < frames; frame++)
        {
            move(frame);
            stage.Graphics.DrawOnly(stage.Renderer);
            cpu.Add(stage.Renderer.CpuMilliseconds);
            var stats = stage.Renderer.ReadStats();
            if (stats.CullingMilliseconds > 0) gpu.Add(stats.CullingMilliseconds);
            if (stats.FrameMilliseconds > 0) whole.Add(stats.FrameMilliseconds);
        }
        if (sixHundredFrames)
            Console.WriteLine($"Mean over {cpu.Count} CPU and {whole.Count} GPU samples: CPU {cpu.Average():F3} ms, GPU {whole.Average():F3} ms");
        return (Median(cpu), Median(gpu), Median(whole));
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }

    /// <summary>With FLUXION_BENCH_PASSES=1, the GPU's time over each pass: the median of its times over frames of the
    /// last view, each the last of several drawn back to back, and the least of them, which neither a clock slowed
    /// down nor another program's work on the GPU can have added to.</summary>
    private static void Passes(Stage stage)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_BENCH_PASSES") != "1") return;
        stage.Renderer.ProfilePasses = true;
        var times = new Dictionary<string, List<double>>();
        var passes = new List<string>();
        // A device's timings are a frame's when read after each frame.
        for (var frame = 0; frame < PassesSettling + PassesTimed; frame++)
        {
            stage.Draw(PassesBackToBack);
            stage.Renderer.ReadStats();
            var timings = stage.Renderer.ReadPassTimings();
            if (frame < PassesSettling) continue;
            foreach (var (pass, milliseconds) in timings)
            {
                if (!times.TryGetValue(pass, out var each))
                {
                    times[pass] = each = new List<double>(PassesTimed);
                    passes.Add(pass);
                }
                each.Add(milliseconds);
            }
        }
        foreach (var pass in passes) Console.WriteLine($"    {pass}: {Median(times[pass]):F3} ms (least {times[pass].Min():F3})");
        stage.Renderer.ProfilePasses = false;
    }
}

/// <summary>A game's geometry: each folder at its top with models in it drawn as one scene, every model in it where its
/// nodes put it, along each path at 1080p; what culling did, the GPU's time and a picture of each, for a person to look
/// at.</summary>
static class Games
{
    public static void Run(GameFiles files, string game, string pictures)
    {
        foreach (var area in Directory.EnumerateDirectories(game))
        {
            if (Path.GetFileName(area).StartsWith('.')) continue;
            var models = new List<(string Name, ImportedModel Model)>();
            foreach (var file in Directory.EnumerateFiles(area, "*.glb", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(area, "*.gltf", SearchOption.AllDirectories)))
            {
                if (file.EndsWith(".col.glb", StringComparison.OrdinalIgnoreCase) || file.Contains(Path.DirectorySeparatorChar + ".fluxion")) continue;
                try
                {
                    models.Add((Path.GetRelativePath(game, file), ImportedModel.Read(File.ReadAllBytes(file))));
                }
                catch (Exception failed)
                {
                    Console.WriteLine($"{Path.GetRelativePath(game, file)}: not read: {failed.Message}");
                }
            }
            if (models.Count > 0) Draw(files, Path.GetFileName(area), models, pictures);
            foreach (var (_, model) in models) model.Dispose();
        }
    }

    private static void Draw(GameFiles files, string area, List<(string Name, ImportedModel Model)> models, string pictures)
    {
        foreach (var (name, backend) in (ReadOnlySpan<(string, Fluxion.Rhi.Backend)>)
                 [("Direct3D 12", Fluxion.Rhi.Backend.D3D12), ("Vulkan", Fluxion.Rhi.Backend.Vulkan), ("Direct3D 11", Fluxion.Rhi.Backend.D3D11)])
        {
            using var graphics = GraphicsDevice.Offscreen(1920, 1080, software: false, backend: backend);
            var meshShaders = (graphics.Device.Caps.Features & Features.MeshShaders) != 0 && backend != Fluxion.Rhi.Backend.D3D11;
            foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
            {
                using var stage = new Stage(graphics, files, path);
                var spawned = new Models.Spawned();
                foreach (var (file, model) in models) Models.Spawn(stage, model, file, spawned);
                Models.Frame(stage, spawned);
                stage.Draw(8);
                double gpu = 0;
                for (var frame = 0; frame < 8; frame++)
                {
                    stage.Draw();
                    gpu += stage.Renderer.ReadStats().CullingMilliseconds;
                }
                var stats = stage.Renderer.ReadStats();
                var picture = Path.Combine(pictures, "games", $"{area}-{backend}-{path}.png");
                graphics.SaveCapture(picture);
                Console.WriteLine($"{name}, {path}: {area}, {models.Count} models, {stats.Instances} instances ({spawned.Skinned.Count} skinned, " +
                                  $"{spawned.Morphed.Count} morphed): {stats.InstancesSeen + stats.InstancesSeenLate} drawn, {stats.MeshletsSeen} meshlets, " +
                                  $"{stats.Triangles} triangles, overflow {stats.Overflow}; culling, prepass and pyramid {gpu / 8:F3} ms; the CPU " +
                                  $"{stage.Renderer.CpuMilliseconds:F3} ms; {picture}");
            }
        }
    }
}
