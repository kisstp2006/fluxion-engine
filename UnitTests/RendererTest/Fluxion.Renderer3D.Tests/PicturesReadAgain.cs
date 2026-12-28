// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Renderer3D;

/// <summary>A picture whose file changes while materials are drawn with it: read again behind the game, on the graphics card
/// before it is shown, and the one before gone from there.</summary>
static class PicturesReadAgain
{
    private const int Side = 512, LargeSide = 4096, ManyTimes = 100, Attempts = 3, SettledFrames = 6;
    private const long Budget = 16 << 20;
    /// <summary>How much more the card may hold after them, in bytes: a few pictures, not one for each time.</summary>
    private const long MostGrown = 8 << 20;
    /// <summary>What a frame may be held up by one, in milliseconds.</summary>
    private const double Longest = 16;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Name = "res://again.png", LargeName = "res://again-large.png";
        byte[] red = PictureOf(Side, 255, 0), green = PictureOf(Side, 0, 255);
        foreach (var streamed in (bool[])[false, true])
        {
            files.Lay(Name, red);
            files.Lay(Name + ".import", null);
            using var stage = new Stage(graphics, files, path);
            var table = stage.Renderer.Materials;
            if (streamed && !table.Bindless) return;
            if (streamed) table.Streaming.Budget = Budget;
            var pictures = new PictureFiles(files) { ForArray = !table.Bindless };
            stage.Resources.AddLoader(new PictureLoader(pictures));
            var what = $"{path}: a picture {(streamed ? "streamed" : "kept whole")} that changes";
            var picture = stage.Resources.Load<Picture>(Name);
            var nearest = stage.Resources.Add(PictureFiles.NameOf(Name, PictureUse.Colour, PictureFilter.Nearest), pictures.Read(Name, PictureUse.Colour, PictureFilter.Nearest));
            stage.Place(stage.Mesh("shown", Mesh3D.Box(Vector3.One, stage.Resources.Add("shown", new Material { Picture = picture }))), new Vector3(-1, 0, 0));
            stage.Place(stage.Mesh("beside", Mesh3D.Box(Vector3.One, stage.Resources.Add("beside", new Material { Picture = nearest }))), new Vector3(1, 0, 0));
            bool Shows(int redPart, int greenPart)
            {
                var drawn = stage.Draw(2);
                return Pictures.Near(Pictures.At(drawn, graphics.Width, stage.PixelOf(new Vector3(-1, 0, 0.5f))), redPart, greenPart, 0)
                       && Pictures.Near(Pictures.At(drawn, graphics.Width, stage.PixelOf(new Vector3(1, 0, 0.5f))), redPart, greenPart, 0);
            }
            void Change(byte[]? bytes)
            {
                files.Lay(Name, bytes);
                stage.Resources.Reload([Name]);
                stage.Resources.FinishAll();
            }
            check(Shows(255, 0), $"{what} is drawn at first");
            Change(green);
            check(Shows(0, 255) && stage.Resources.Get(nearest)!.Sampling == PictureSampling.Nearest, $"{what} is drawn as it is now, under the handles it had");
            files.Lay(Name + ".import", """{ "filter": "nearest", "wrap": "clamp" }"""u8.ToArray());
            Change(green);
            check(Shows(0, 255) && stage.Resources.Get(picture)!.Sampling == (PictureSampling.Nearest | PictureSampling.ClampU | PictureSampling.ClampV), $"{what}: how it is brought in too");
            Change("no picture"u8.ToArray());
            check(Shows(0, 255), $"{what} into none stays as it was");

            var (places, kept, used) = (table.PictureCount, table.PicturesKept, 0L);
            for (var time = 1; time <= ManyTimes; time++)
            {
                Change(time % 2 == 0 ? green : red);
                stage.Draw();
                if (time == ManyTimes / 10) (places, used) = (table.PictureCount, GraphicsMemory.Used());
            }
            check(Shows(0, 255), $"{what} {ManyTimes} times is drawn as the last");
            stage.Draw(SettledFrames);
            check(table.PicturesKept == kept && Limit.AtMost(table.PictureCount, places), $"{what} {ManyTimes} times leaves no picture behind ({table.PicturesKept} kept, {table.PictureCount} places)");
            var grown = GraphicsMemory.Used() - used;
            Console.WriteLine($"  {what} {ManyTimes} times: {grown / 1024} KB more on the graphics card, of {used / 1024} KB");
            // Windows does not count what Direct3D 11 draws on the processor.
            check(used == 0 || Limit.AtMost(grown, MostGrown), $"{what} {ManyTimes} times takes no more of the graphics card ({grown / 1024} KB more)");

            if (streamed) continue;
            // A large one, uncompressed so that it is as much as can be, never holds a frame up.
            files.Lay(LargeName + ".import", """{ "compression": "uncompressed" }"""u8.ToArray());
            files.Lay(LargeName, PictureOf(LargeSide, 255, 0));
            var large = stage.Resources.Load<Picture>(LargeName);
            stage.Place(stage.Mesh("large", Mesh3D.Box(Vector3.One, stage.Resources.Add("large", new Material { Picture = large }))), new Vector3(0, 1.2f, 0));
            stage.Draw(2);
            // The best of a few: what else the computer does holds a frame up too.
            var (longest, longestFrame) = (double.MaxValue, double.MaxValue);
            for (var attempt = 0; attempt < Attempts && Math.Max(longest, longestFrame) >= Longest; attempt++)
            {
                files.Lay(LargeName, PictureOf(LargeSide, 0, 255));
                stage.Resources.Reload([LargeName]);
                (longest, longestFrame) = (0, 0);
                var started = Stopwatch.GetTimestamp();
                while (stage.Resources.IsReloading && Stopwatch.GetElapsedTime(started).TotalSeconds < 20)
                {
                    var began = Stopwatch.GetTimestamp();
                    stage.Resources.Update();
                    longest = Math.Max(longest, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    began = Stopwatch.GetTimestamp();
                    table.Update(0);
                    table.Send();
                    longestFrame = Math.Max(longestFrame, Stopwatch.GetElapsedTime(began).TotalMilliseconds);
                    graphics.DrawOnly(stage.Renderer);
                }
            }
            Console.WriteLine($"  {path}: {LargeSide} x {LargeSide} uncompressed read again: {longest:F2} ms the longest update, {longestFrame:F2} ms the longest upload");
            check(!stage.Resources.IsReloading && Limit.Below(Math.Max(longest, longestFrame), Longest), $"{path}: a large picture that changes holds no frame up ({longest:F1} and {longestFrame:F1} ms)");
            var shown = Pictures.At(stage.Draw(2), graphics.Width, stage.PixelOf(new Vector3(0, 1.2f, 0.5f)));
            check(Pictures.Near(shown, 0, 255, 0), $"{path}: and is drawn as it is now ({shown})");
        }
        foreach (var name in (string[])[Name, LargeName])
        {
            files.Lay(name, null);
            files.Lay(name + ".import", null);
        }
    }

    private static byte[] PictureOf(int side, byte red, byte green)
    {
        var pixels = new byte[side * side * 4];
        MemoryMarshal.Cast<byte, uint>(pixels.AsSpan()).Fill(red | (uint)green << 8 | 0xFF000000);
        return Fluxion.Image.Image.EncodePng(pixels, side, side);
    }
}
