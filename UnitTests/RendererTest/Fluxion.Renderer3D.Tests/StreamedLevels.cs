// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>Meshes' levels streamed a page at a time, two balls far apart: flown in to one and out again, the streamed
/// balls are drawn as the same balls kept whole are, pixel for pixel, at every step where no page they needed was
/// missing; with a budget that holds one ball near but not both, going over to the other stays within it, drops the
/// first one's pages for the second's, and draws the second as the whole one is.</summary>
static class StreamedLevels
{
    private const float Near = 2.5f, Far = 120, Apart = 40;
    private const int Steps = 16, Settling = 4;
    /// <summary>More than the balls' pages take, and what a frame may bring of them: some frames bring less than they
    /// ask for.</summary>
    private const long Plenty = 64 << 20, FrameBytes = 48 << 10;
    /// <summary>Pixels that may differ where the two draw the same meshlets, in another order.</summary>
    private const int SameDrawing = 4;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // The whole balls' pictures first: one renderer at a time holds the device's bindless room.
        var wholePictures = new List<byte[]>();
        byte[] wholeOther;
        using (var whole = Staged(graphics, files, path, 0))
        {
            foreach (var distance in Flight()) wholePictures.Add(Drawn(whole, -Apart, distance).Picture);
            wholeOther = Drawn(whole, Apart, Near).Picture;
        }
        var (most, missedSteps, worst, loaded, step) = (0L, 0, 0, 0, 0);
        int pages;
        using (var streamed = Staged(graphics, files, path, Plenty))
        {
            streamed.Renderer.GeometryPerFrame = FrameBytes;
            foreach (var distance in Flight())
            {
                var (picture, stats) = Drawn(streamed, -Apart, distance);
                var differing = Pictures.Differing(picture, wholePictures[step++]);
                most = Math.Max(most, stats.KeptBytes);
                loaded += stats.Loaded;
                if (stats.Missing > 0) missedSteps++;
                else worst = Math.Max(worst, differing);
            }
            pages = streamed.Renderer.GeometryStreaming.Pages;
        }
        check(pages > 0 && loaded > 0, $"{path}: streamed balls' {pages} pages come as one is neared: {loaded} brought");
        check(Limit.AtMost(worst, SameDrawing), $"{path}: and where none they need is missing they are drawn as the whole balls are ({worst} pixels differ at worst, {missedSteps} of {2 * Steps + 1} steps missing pages)");
        check(Limit.AtMost(missedSteps * 4, Steps), $"{path}: at {FrameBytes >> 10} KB a frame few steps miss a page: {missedSteps}");

        // A budget that holds one ball near and the other far, but not both near.
        var budget = most + most / 4;
        using var tight = Staged(graphics, files, path, budget);
        var (over, dropped) = (0L, 0);
        foreach (var distance in Flight()) over = Math.Max(over, Drawn(tight, -Apart, distance).Stats.KeptBytes - budget);
        var other = Drawn(tight, Apart, Near);
        dropped += other.Stats.Dropped;
        for (var frame = 1; frame < Settling; frame++)
        {
            other = Drawn(tight, Apart, Near);
            over = Math.Max(over, other.Stats.KeptBytes - budget);
            dropped += other.Stats.Dropped;
        }
        check(Limit.AtMost(over, 0) && dropped > 0, $"{path}: with {budget >> 10} KB it keeps within it ({over} bytes over at worst) and drops the first ball's pages for the second's: {dropped}");
        check(other.Stats.Missing == 0 && Limit.AtMost(Pictures.Differing(other.Picture, wholeOther), SameDrawing),
              $"{path}: and draws the second ball near as the whole one is ({other.Stats.Missing} pages missing)");
    }

    /// <summary>From far to near and back, a step a frame.</summary>
    private static IEnumerable<float> Flight()
    {
        for (var step = 0; step <= 2 * Steps; step++)
        {
            var toward = step <= Steps ? step : 2 * Steps - step;
            yield return Far * MathF.Pow(Near / Far, (float)toward / Steps);
        }
    }

    /// <summary>Two balls <see cref="Apart"/> either side of the middle, streamed within <paramref name="budget"/>
    /// bytes, or kept whole for none.</summary>
    private static Stage Staged(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, long budget)
    {
        var stage = new Stage(graphics, files, path);
        stage.Renderer.GeometryBudget = budget;
        var white = stage.Colour("white", Vector4.One);
        stage.Place(stage.Mesh("left", Mesh3D.Sphere(1, 192, 96, white)), new Vector3(-Apart, 0, 0));
        stage.Place(stage.Mesh("right", Mesh3D.Sphere(1, 192, 96, white)), new Vector3(Apart, 0, 0));
        return stage;
    }

    /// <summary>The balls seen from <paramref name="distance"/> in front of <paramref name="across"/> in one frame, and
    /// what that frame streamed.</summary>
    private static (byte[] Picture, GeometryStreaming3D Stats) Drawn(Stage stage, float across, float distance)
    {
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(across, 0, distance);
        var picture = stage.Draw();
        return (picture, stage.Renderer.GeometryStreaming);
    }
}
