// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Import;
using Fluxion.Renderer3D;

/// <summary>Where the memory of Lumberyard Bistro goes, step by step: a stage of nothing drawn first, for what the
/// device and its shaders take; Bistro read; its pictures and meshes made for the renderer and let go; then as the
/// Import plugin loads a model, made again, the importer's pictures given back, kept in a stage and drawn, and drawn a
/// few frames more, by when what the first frame sent up has been let go. Each step says the process's private bytes,
/// what the GC holds and how much of it is live, and the working set; the run ends with the most the process ever
/// held.</summary>
static class MemoryUse
{
    public const double Gigabyte = 1 << 30;
    private const int MoreFrames = 4;

    public static void Run(GameFiles files, string folder, GraphicsDevice graphics)
    {
        Say("at the start");
        using (var empty = new Stage(graphics, files, GeometryPath3D.Compute)) empty.Draw();
        Say("a stage of nothing drawn");
        using var model = Bistro.ReadIfThere(folder);
        if (model is null)
        {
            Console.WriteLine($"memory: no Bistro in {folder}");
            return;
        }
        long encoded = 0, blocks = 0;
        foreach (var image in model.Images) (encoded, blocks) = (encoded + image.Encoded.Length, blocks + image.Data.Length);
        Say("Bistro read", $"the importer's pictures {encoded / Gigabyte:F2} GB of files and {blocks / Gigabyte:F2} GB of blocks");
        MadeOnce(model);
        Say("those let go");
        Drawn(graphics, files, model);
        Say("the stage let go");
        using var process = Process.GetCurrentProcess();
        Console.WriteLine($"memory: the most the process held was {process.PeakWorkingSet64 / Gigabyte:F2} GB");
    }

    private static void MadeOnce(ImportedModel model)
    {
        var pictures = new Picture?[model.Images.Count];
        long levels = 0, sources = 0;
        for (var image = 0; image < pictures.Length; image++)
        {
            if (ModelMeshes3D.PictureOf(model.Images[image], default) is not { } picture) continue;
            foreach (var level in picture.Levels) levels += level.Length;
            sources += picture.Source?.Length ?? 0;
            pictures[image] = picture;
        }
        Say("its pictures made", $"{levels / Gigabyte:F2} GB of levels and {sources / Gigabyte:F2} GB of files kept with them");
        var meshes = new Mesh3D[model.Meshes.Count];
        for (var mesh = 0; mesh < meshes.Length; mesh++) meshes[mesh] = ModelMeshes3D.MeshOf(model.Meshes[mesh], []);
        Say("its meshes made");
    }

    private static void Drawn(GraphicsDevice graphics, GameFiles files, ImportedModel model)
    {
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        var drawing = ModelMeshes3D.Prepare(model);
        for (var image = 0; image < model.Images.Count; image++) model.ReleaseImage(image);
        Say("made for the renderer again, the importer's pictures given back");
        Models.Place(stage, model, drawing.Keep(model, stage.Resources, "bistro/"), new Models.Spawned());
        stage.Draw();
        Say("drawn");
        stage.Draw(MoreFrames);
        Say($"drawn {MoreFrames} frames more");
    }

    /// <summary>The process's memory now, then the GC's live bytes after a full collection.</summary>
    private static void Say(string when, string? what = null)
    {
        using var process = Process.GetCurrentProcess();
        var (privateBytes, workingSet, heap) = (process.PrivateMemorySize64, process.WorkingSet64, GC.GetTotalMemory(false));
        var live = GC.GetTotalMemory(true);
        process.Refresh();
        Console.WriteLine($"memory, {when}: private {privateBytes / Gigabyte:F2} GB, {process.PrivateMemorySize64 / Gigabyte:F2} GB once collected; " +
                          $"GC heap {heap / Gigabyte:F2} GB, {live / Gigabyte:F2} GB live; working set {workingSet / Gigabyte:F2} GB" +
                          (what is null ? "" : $"; {what}"));
    }
}
