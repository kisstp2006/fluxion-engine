// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

/// <summary>The files of an interface - its font, one a control names, its pictures, its themes - that change while it is shown: it is then drawn as one
/// that began with them.</summary>
static class ReadAgainTests
{
    private const uint Width = 320, Height = 160;
    private const string FontId = "uid://3f1b6f0a-3f3c-4f8a-9a52-0f6f3a3c1e01";

    /// <summary>What a project's files are: before, and after.</summary>
    private sealed record Look(string Font, string OwnFont, byte[] Picture, int PictureWidth, string Ground, string Words)
    {
        public void WriteTo(string folder)
        {
            File.Copy(Fonts2D.SystemFontNamed(Font), Path.Combine(folder, "all.ttf"), overwrite: true);
            File.Copy(Fonts2D.SystemFontNamed(OwnFont), Path.Combine(folder, "own.ttf"), overwrite: true);
            File.WriteAllBytes(Path.Combine(folder, "picture.png"), Fluxion.Image.Image.EncodePng(Picture, PictureWidth, 1));
            File.WriteAllText(Path.Combine(folder, "base.theme"), $$"""{ "fluxion_theme": 1, "types": { "Panel": { "background": "{{Ground}}" } } }""");
            File.WriteAllText(Path.Combine(folder, "ui.theme"), $$"""{ "fluxion_theme": 1, "base": "base.theme", "font_color": "{{Words}}" }""");
        }
    }

    private static readonly Look Before = new("arial.ttf", "times.ttf", [255, 0, 0, 255], 1, "#204060", "#ffffff"),
                                 After = new("cour.ttf", "georgia.ttf", [0, 255, 0, 255, 0, 0, 255, 255], 2, "#604020", "#ffff00");
    private static readonly string[] Files = ["all.ttf", "own.ttf", "picture.png", "base.theme", "ui.theme"];

    public static void Run(string pictures)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-interface-again-" + Environment.ProcessId);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), $$"""
            { "fluxion_project": 2, "plugins": { "enabled": ["UI", "Renderer2D"] }, "text": { "font": "{{FontId}}" }, "gui": { "theme": "res://ui.theme" } }
            """);
        File.WriteAllText(Path.Combine(folder, "all.ttf.uid"), FontId);
        After.WriteTo(folder);
        byte[] wanted;
        using (var application = App(folder, pictures)) wanted = Shown(application);
        Before.WriteTo(folder);
        using (var application = App(folder, pictures))
        {
            var before = Shown(application);
            Check.That(!before.AsSpan().SequenceEqual(wanted), "two looks of one interface");
            foreach (var file in Files) After.WriteOne(folder, file);
            var outcome = application.Resources.Reload([.. Files.Select(file => "res://" + file)]);
            application.Resources.FinishAll();
            Check.That(outcome.Read.Count == Files.Length, $"each of its files is read again: {string.Join(", ", outcome.Read)}; not {string.Join(", ", outcome.Wrong.Concat(outcome.Kept))}");
            application.RunFrame();
            application.RunFrame();
            var now = application.Graphics!.ReadPixels();
            File.WriteAllBytes(Path.Combine(pictures, "interface-again.png"), Fluxion.Image.Image.EncodePng(now, (int)Width, (int)Height));
            var (most, count) = Apart(now, wanted);
            Check.That(most <= Rounding, $"an interface whose files change is drawn as one that began with them; {count} colours are off, by {most} at most");

            // Mistakes leave what was there.
            foreach (var file in Files) File.WriteAllText(Path.Combine(folder, file), "{ nothing of the kind");
            outcome = application.Resources.Reload([.. Files.Select(file => "res://" + file)]);
            application.Resources.FinishAll();
            application.RunFrame();
            Check.That(outcome.Wrong.Count == Files.Length && application.Graphics.ReadPixels().AsSpan().SequenceEqual(now), "and files that are broken leave it as it was");
        }
    }

    /// <summary>A letter that lies elsewhere in the atlas is read there with another rounding.</summary>
    private const int Rounding = 1;

    /// <summary>How much two pictures differ: by how much where they do most, and in how many colours of their pixels.</summary>
    private static (int Most, int Count) Apart(byte[] one, byte[] other)
    {
        var (most, count) = (0, 0);
        for (var index = 0; index < one.Length; index++)
            if (one[index] != other[index]) (most, count) = (Math.Max(most, Math.Abs(one[index] - other[index])), count + 1);
        return (most, count);
    }

    private static void WriteOne(this Look look, string folder, string file)
    {
        var aside = Directory.CreateDirectory(Path.Combine(folder, "aside")).FullName;
        look.WriteTo(aside);
        File.Copy(Path.Combine(aside, file), Path.Combine(folder, file), overwrite: true);
    }

    private static TestApp App(string folder, string pictures) => new(new GameApplicationOptions
    {
        Backend = Backend.None, Width = Width, Height = Height, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
        CapturePath = Path.Combine(pictures, "interface-again-run.png"), FixedFrameSeconds = 1f / 60, ShowConsole = false,
        GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(Environment.GetEnvironmentVariable("FLUXION_TEST_BACKEND") ?? "Auto", ignoreCase: true),
    });

    private sealed class Screen : GameState
    {
        protected override void OnActivated()
        {
            var screen = World.Spawn(new CanvasLayer(), Control.Fill());
            var ground = World.Spawn(At(0, 0, Width, Height), new PanelContainer());
            var words = World.Spawn(At(10, 10, 200, 40), new Label());
            words.SetUiText("Words of all");
            var own = World.Spawn(At(10, 60, 200, 40), new Label(), new ThemeOverride { OverrideFont = true, OverrideFontSize = true, FontSize = 28 });
            own.SetUiText("Words of one");
            own.SetUiFont("res://own.ttf");
            var picture = World.Spawn(At(230, 20, 64, 64), new TextureRect());
            picture.SetUiTexture("res://picture.png");
            foreach (var control in (Entity[])[ground, words, own, picture]) control.SetParent(screen);
        }

        private static Control At(float x, float y, float width, float height) =>
            new() { Placement = ControlPosition.Anchored, OffsetLeft = x, OffsetTop = y, Width = ControlSize.Fixed(width), Height = ControlSize.Fixed(height) };
    }

    private static byte[] Shown(TestApp application)
    {
        application.SetState(new Screen());
        application.RunFrame();
        application.RunFrame();
        return application.Graphics!.ReadPixels();
    }
}
