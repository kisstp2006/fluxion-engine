// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>What a project says of fonts: its default one, and those for letters that one lacks.</summary>
static class FontsOfAProject
{
    private const uint Width = 256, Height = 96;
    /// <summary>How many columns of the picture the first letter is in, at the least.</summary>
    private const int FirstLetter = 24;
    /// <summary>A cloud and an umbrella among letters.</summary>
    private const string Words = "A\u2601b\u2602";
    private const string Latin = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1d01", Symbols = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1d02",
                         Gone = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1dff";

    public static void Run(string folder, Action<bool, string> check)
    {
        byte[] In(string name, string text, Action<GameApplication>? change = null)
        {
            var project = Path.Combine(folder, name);
            Directory.CreateDirectory(project);
            foreach (var (file, id) in ((string, string)[])[("arial.ttf", Latin), ("seguisym.ttf", Symbols)])
            {
                File.Copy(Fonts2D.SystemFontNamed(file), Path.Combine(project, file));
                File.WriteAllText(Path.Combine(project, file + ".uid"), id);
            }
            File.WriteAllText(Path.Combine(project, "project.fluxion"), $$"""{ "fluxion_project": 2, "text": {{text}} }""");
            using var application = new GameApplication(new GameApplicationOptions
            {
                Backend = Fluxion.Platform.Backend.None, CapturePath = Path.Combine(folder, name + ".png"), Width = Width, Height = Height,
                ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D"],
            });
            change?.Invoke(application);
            return Draw(application, name);
        }

        var systems = In("fonts-none", "{}");
        var latin = In("fonts-default", $$"""{ "font": "{{Latin}}" }""");
        var both = In("fonts-both", $$"""{ "font": "{{Latin}}", "fallback_fonts": ["{{Symbols}}"] }""");
        check(!Columns(systems, 0, FirstLetter).SequenceEqual(Columns(latin, 0, FirstLetter)), "words with no font of their own are in the project's");
        check(!latin.AsSpan().SequenceEqual(both), "a letter it lacks comes from the project's font for missing letters");
        check(Columns(latin, 0, FirstLetter).SequenceEqual(Columns(both, 0, FirstLetter)), "and its own letters stay as they are");
        var changed = In("fonts-changed", $$"""{ "font": "{{Latin}}" }""", application =>
        {
            Draw(application, "fonts-before");
            var fonts = application.Plugins.Service<Graphics2D>().Fonts;
            fonts.Fallbacks = [fonts.Load(AssetId.Parse(Symbols))];
        });
        check(changed.AsSpan().SequenceEqual(both), "a running game names other such fonts, and what was seen before follows");
        var wrong = Path.Combine(folder, "fonts-again", "arial.ttf");
        var again = In("fonts-again", $$"""{ "font": "{{Latin}}", "fallback_fonts": ["{{Symbols}}"] }""", application =>
        {
            // The two change places while words are shown in them, and back again.
            void Give(string arial, string symbols)
            {
                foreach (var (file, font) in ((string, string)[])[(wrong, arial), (wrong.Replace("arial", "seguisym"), symbols)]) File.Copy(Fonts2D.SystemFontNamed(font), file, overwrite: true);
                application.Resources.Reload(["res://arial.ttf", "res://seguisym.ttf"]);
                application.Resources.FinishAll();
            }
            Draw(application, "fonts-again-before");
            Give("seguisym.ttf", "arial.ttf");
            check(!Draw(application, "fonts-again-swapped").AsSpan().SequenceEqual(both), "a font whose file is another one by now is shown so");
            Give("arial.ttf", "seguisym.ttf");
        });
        check(again.AsSpan().SequenceEqual(both), "and as it was, once the file is");
        check(In("fonts-gone", $$"""{ "font": "{{Gone}}", "fallback_fonts": ["{{Gone}}"] }""").AsSpan().SequenceEqual(systems), "and fonts that are not there leave the words in the system's");
    }

    private static byte[] Columns(byte[] pixels, int from, int to)
    {
        var columns = new List<byte>();
        for (var row = 0; row < Height; row++) columns.AddRange(pixels.AsSpan((row * (int)Width + from) * 4, (to - from) * 4));
        return [.. columns];
    }

    private static byte[] Draw(GameApplication application, string name)
    {
        var graphics = application.Graphics!;
        var world = new GameWorld(new FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>().ClearColor = Color.Black;
        world.Spawn(Transform2D.At(0, 0), new Text2D { Size = 48 }).SetText(Words);
        var picture = graphics.CreatePicture(Width, Height, name);
        try
        {
            application.Plugins.Service<Graphics2D>().Renderer!.Render(world, View2D.Screen(Width, Height), new RenderTarget(default, picture, Width, Height, Color4.Black));
            var pixels = new byte[Width * Height * 4];
            graphics.Device.ReadTexture(picture, pixels);
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
            return pixels;
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }
}
