// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>More letters than one sheet of them holds, one size after another and all at once.</summary>
static class ManyLetters
{
    private const uint Side = 1024;
    private const int Letters = 2000, LettersInALine = 50;

    public static void Run(Func<GameApplication> make, Action<bool, string> check)
    {
        using var application = make();
        var words = Words(application.Plugins.Service<Graphics2D>());
        foreach (var size in (float[])[64, 65, 66, 67])
        {
            using var fresh = make();
            var (drawn, wanted) = (Draw(application, $"letters-{size}", (words, size)), Draw(fresh, $"letters-{size}-fresh", (words, size)));
            check(Same(drawn, wanted), $"{Letters} letters at {size} are drawn after those of other sizes as in a game that shows no others");
        }
        {
            using var fresh = make();
            var (half, rest) = (words[..(words.Length / 2)], words[(words.Length / 2)..]);
            var both = Draw(fresh, "letters-together", (half, 64), (rest, 65), (half, 66));
            Draw(fresh, "letters-between", (rest, 70), (half, 71));
            check(Same(Draw(fresh, "letters-again", (half, 64), (rest, 65), (half, 66)), both), "and what is seen together is drawn as before once it is seen again");
            // More than any sheet holds: said, and not the end of the game.
            Draw(fresh, "letters-too-many", (words, 260), (words, 261));
            const int RestWhenFull = 120;
            for (var pass = 0; pass < RestWhenFull; pass++) Draw(fresh, "letters-few", ("few", 20));
            check(Same(Draw(fresh, "letters-after", (half, 64), (rest, 65), (half, 66)), both), "more than there is any room for spoils nothing that is seen a while after it");
        }
    }

    /// <summary>Whether two pictures show the same: a letter in another place of its sheet is read a hair beside where it was.</summary>
    private static bool Same(byte[] one, byte[] other)
    {
        const int Hair = 2;
        var most = 0;
        for (var at = 0; at < one.Length; at++) most = Math.Max(most, Math.Abs(one[at] - other[at]));
        if (most > 0) Console.WriteLine($"  the pictures differ by {most} of 255 at most");
        return most <= Hair;
    }

    /// <summary>The first letters the system's font has, in lines.</summary>
    private static string Words(Graphics2D graphics)
    {
        var face = graphics.Fonts.FaceOf(FontId.None)!.Face;
        var words = new StringBuilder();
        var count = 0;
        for (var letter = 0x21; count < Letters; letter++)
        {
            if (!Rune.IsValid(letter) || char.IsWhiteSpace((char)letter) || !face.Has(letter)) continue;
            words.Append(new Rune(letter).ToString());
            if (++count % LettersInALine == 0) words.Append('\n');
        }
        return words.ToString();
    }

    private static byte[] Draw(GameApplication application, string name, params ReadOnlySpan<(string Words, float Size)> labels)
    {
        var graphics = application.Graphics!;
        var world = new GameWorld(new FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>().ClearColor = Color.Black;
        var left = 0f;
        foreach (var (words, size) in labels)
        {
            world.Spawn(Transform2D.At(left, 0), new Text2D { Size = size }).SetText(words);
            left += 200;
        }
        var view = View2D.Screen(Side, Side) with { X = Side * 2, Y = Side * 2, ZoomX = 0.25f, ZoomY = 0.25f };
        var picture = graphics.CreatePicture(Side, Side, name);
        try
        {
            application.Plugins.Service<Graphics2D>().Renderer!.Render(world, view, new RenderTarget(default, picture, Side, Side, Color4.Black));
            var pixels = new byte[Side * Side * 4];
            graphics.Device.ReadTexture(picture, pixels);
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), Fluxion.Image.Image.EncodePng(pixels, (int)Side, (int)Side));
            return pixels;
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }
}
