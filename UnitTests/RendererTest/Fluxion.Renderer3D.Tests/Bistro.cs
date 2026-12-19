// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Import;
using Fluxion.Renderer3D;

/// <summary>Lumberyard Bistro's exterior, read from the folder it was unpacked to with its DDS pictures, walked through
/// at 1080p on Direct3D 12 and Vulkan along each path, its meshes' levels streamed within each budget given, in
/// megabytes. Each walk says the budget, the most the pages held and what every page kept at once would, the pages
/// brought and dropped, the frames that
/// drew a part coarser than its error allows because a page was missing, and the GPU's time over culling, the prepass
/// and the depth pyramid and the CPU's over the frame; a few frames are saved to look at.</summary>
static class Bistro
{
    private const string Exterior = "BistroExterior.fbx";
    private const string Textures = "Textures";
    private const uint Width = 1920, Height = 1080;
    /// <summary>The budget a walk is given unless told otherwise.</summary>
    public const int StatedMegabytes = 32;
    /// <summary>The pictures' budget unless told otherwise: their levels kept as finely as the culling sees them.</summary>
    public const int StatedTextureMegabytes = 512;
    /// <summary>A brisk walk at sixty frames a second, an eye's height above the lowest of the scene.</summary>
    private const float Speed = 3, FrameSeconds = 1f / 60, EyeHeight = 1.7f;
    private const float NearPlane = 0.05f, FarPlane = 1000;
    private const int Saved = 4;
    private const float Megabyte = 1 << 20;

    public static void Run(GameFiles files, string folder, string pictures, ReadOnlySpan<int> megabytes, int textureMegabytes)
    {
        using var model = Read(folder);
        foreach (var (name, backend) in (ReadOnlySpan<(string, Fluxion.Rhi.Backend)>)[("Direct3D 12", Fluxion.Rhi.Backend.D3D12), ("Vulkan", Fluxion.Rhi.Backend.Vulkan)])
        {
            using var graphics = GraphicsDevice.Offscreen(Width, Height, software: false, backend: backend);
            var meshShaders = (graphics.Device.Caps.Features & Fluxion.Rhi.Features.MeshShaders) != 0;
            foreach (var path in meshShaders ? [GeometryPath3D.Compute, GeometryPath3D.MeshShaders] : (GeometryPath3D[])[GeometryPath3D.Compute])
                foreach (var budget in megabytes)
                    Walk(graphics, files, path, model, (long)budget << 20, (long)textureMegabytes << 20, $"{name}, {path}", Path.Combine(pictures, "bistro", $"{backend}-{path}-{budget}MB"));
        }
    }

    /// <summary>The exterior with its pictures from the folder it was unpacked to, or null where it is not there.</summary>
    public static ImportedModel? ReadIfThere(string folder) => File.Exists(Path.Combine(folder, Exterior)) ? Read(folder) : null;

    private static ImportedModel Read(string folder)
    {
        var started = Stopwatch.GetTimestamp();
        var options = new ImportOptions { Flags = new ImportOptions().Flags | ImportFlags.FetchImages, Fetch = name => Fetch(folder, name) };
        var model = ImportedModel.Read(File.ReadAllBytes(Path.Combine(folder, Exterior)), options);
        Console.WriteLine($"Bistro: read in {Stopwatch.GetElapsedTime(started).TotalSeconds:F1} s, {model.Meshes.Count} meshes, {model.Images.Count} pictures");
        return model;
    }

    /// <summary>A picture the FBX names: beside it, in its textures folder, or by its name alone from either.</summary>
    private static byte[]? Fetch(string folder, string name)
    {
        var relative = name.Replace('\\', Path.DirectorySeparatorChar);
        foreach (var candidate in (ReadOnlySpan<string>)[Path.Combine(folder, relative), Path.Combine(folder, Textures, Path.GetFileName(relative)),
                                                        Path.Combine(folder, Path.GetFileName(relative))])
            if (File.Exists(candidate)) return File.ReadAllBytes(candidate);
        return null;
    }

    /// <summary>The box round the middle four fifths of <paramref name="middles"/> on each axis.</summary>
    public static (Vector3 Low, Vector3 High) Middling(List<Vector3> middles)
    {
        const int Outer = 10;
        float[] xs = [.. middles.Select(middle => middle.X)], ys = [.. middles.Select(middle => middle.Y)], zs = [.. middles.Select(middle => middle.Z)];
        Array.Sort(xs);
        Array.Sort(ys);
        Array.Sort(zs);
        var (first, last) = (middles.Count / Outer, middles.Count - 1 - middles.Count / Outer);
        return (new Vector3(xs[first], ys[first], zs[first]), new Vector3(xs[last], ys[last], zs[last]));
    }

    private static void Walk(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, ImportedModel model, long budget, long textureBudget, string what,
        string saveAs)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Renderer.GeometryBudget = budget;
        stage.Renderer.TextureBudget = textureBudget;
        var spawned = new Models.Spawned();
        Models.Spawn(stage, model, "bistro", spawned);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, NearPlane, FarPlane);
        // Along the longer side of where most of its instances are, through the middle, from one end to the other,
        // looking ahead: a sky or a ground far bigger than the rest would leave the street a speck.
        var (low, high) = Middling(spawned.Middles);
        var middle = (low + high) / 2;
        var alongX = high.X - low.X >= high.Z - low.Z;
        var (from, to) = alongX
            ? (new Vector3(low.X, low.Y + EyeHeight, middle.Z), new Vector3(high.X, low.Y + EyeHeight, middle.Z))
            : (new Vector3(middle.X, low.Y + EyeHeight, low.Z), new Vector3(middle.X, low.Y + EyeHeight, high.Z));
        var ahead = Vector3.Normalize(to - from);
        var facing = Quaternion.CreateFromYawPitchRoll(MathF.Atan2(-ahead.X, -ahead.Z), 0, 0);
        var frames = (int)(Vector3.Distance(from, to) / (Speed * FrameSeconds));
        Console.WriteLine($"{what}: {spawned.Middles.Count} instances from {low} to {high}, walked from {from} to {to} in {frames} frames");
        ref var camera = ref stage.Camera.Get<Transform3D>().Value;
        var (most, mostNeeded, loaded, dropped, missingFrames, mostMissing) = (0L, 0L, 0, 0, 0, 0);
        var (mostTexture, finerPictures, coarserPictures, coarseFrames) = (0L, 0, 0, 0);
        double gpu = 0, cpu = 0;
        Directory.CreateDirectory(Path.GetDirectoryName(saveAs)!);
        for (var frame = 0; frame <= frames; frame++)
        {
            camera.Position = Vector3.Lerp(from, to, (float)frame / frames);
            camera.Rotation = facing;
            stage.Draw();
            var streaming = stage.Renderer.GeometryStreaming;
            var stats = stage.Renderer.ReadStats();
            (most, mostNeeded) = (Math.Max(most, streaming.KeptBytes), Math.Max(mostNeeded, streaming.NeededBytes));
            (loaded, dropped) = (loaded + streaming.Loaded, dropped + streaming.Dropped);
            if (frame > 0 && streaming.Missing > 0) missingFrames++;
            mostMissing = Math.Max(mostMissing, streaming.Missing);
            var pictures = stage.Renderer.TextureStreaming;
            (mostTexture, finerPictures, coarserPictures) = (Math.Max(mostTexture, pictures.KeptBytes), finerPictures + pictures.Finer, coarserPictures + pictures.Coarser);
            if (pictures.Missing > 0) coarseFrames++;
            (gpu, cpu) = (gpu + stats.CullingMilliseconds, cpu + stage.Renderer.CpuMilliseconds);
            if (frame % (frames / Saved) == 0) graphics.SaveCapture($"{saveAs}-{frame}.png");
        }
        var last = stage.Renderer.GeometryStreaming;
        Console.WriteLine($"{what}: a budget of {budget / Megabyte:F0} MB held at most {most / Megabyte:F1} MB, a frame needed at most {mostNeeded / Megabyte:F1} MB, " +
                          $"of the {last.PagedBytes / Megabyte:F1} MB " +
                          $"of all {last.Pages} pages; {loaded} brought, " +
                          $"{dropped} dropped; {missingFrames} of {frames} frames missing a page (at most {mostMissing}); culling, prepass and " +
                          $"pyramid {gpu / (frames + 1):F3} ms, the CPU {cpu / (frames + 1):F3} ms a frame; {saveAs}-*.png");
        var textures = stage.Renderer.TextureStreaming;
        Console.WriteLine($"{what}: {textures.Pictures} pictures within {textureBudget / Megabyte:F0} MB held at most {mostTexture / Megabyte:F1} MB " +
                          $"of their {textures.WholeBytes / Megabyte:F1} MB; {finerPictures} made finer, {coarserPictures} coarser; " +
                          $"{coarseFrames} of {frames} frames with a picture coarser than seen");
    }
}
