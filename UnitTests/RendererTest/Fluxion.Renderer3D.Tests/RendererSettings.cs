// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What the 3D renderer is set to, by the project file, a plugin and the game: every setting reaches it and all that draws for it,
/// presets may be added, and a project that says nothing new stays as it was.</summary>
static class RendererSettings
{
    /// <summary>One picture as the mean of several, each moved by another part of a pixel, as those of a film are: its edges are smooth, and nothing else is changed.</summary>
    private static void MovedWithinPixels(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Steps = 16, Channels = 4, Black = 4, White = 251;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var white = stage.Resources.Add("white", new Material { Name = "white", Color = Vector4.One, Unlit = true });
        stage.Place(stage.Mesh("tilted", Mesh3D.Box(new Vector3(0.5f), white)), Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.2f));
        var still = stage.Draw();
        var sum = new int[still.Length];
        for (var step = 0; step < Steps; step++)
        {
            stage.Renderer.PixelShift = CameraView3D.WithinPixel(step);
            foreach (var (at, value) in stage.Draw().Index()) sum[at] += value;
        }
        stage.Renderer.PixelShift = default;
        var again = stage.Draw();

        int Between(Func<int, int> at) => Enumerable.Range(0, still.Length / Channels).Count(pixel => at(pixel * Channels) is > Black and < White);
        var (edges, smooth) = (Between(at => still[at]), Between(at => sum[at] / Steps));
        var moved = Math.Abs(still.Where(static (_, at) => at % Channels == 0).Sum(static value => value) - sum.Where(static (_, at) => at % Channels == 0).Sum() / (double)Steps) / 255;
        check(edges == 0 && smooth > 50, $"{path}: a tilted square has no pixel between black and white, and {smooth} of them as the mean of {Steps} pictures ({edges})");
        check(moved < smooth, $"{path}: it is as large as it was, but for {moved:0.0} pixels");
        check(again.AsSpan().SequenceEqual(still), $"{path}: and is what it was once it is moved no more");
    }

    private const string Everything = """
        {
          "fluxion_project": 2,
          "rendering_3d": {
            "quality": "handheld",
            "presets": [
              {
                "name": "handheld",
                "from": "medium",
                "render_scale": 0.5,
                "most_shadowed_lights": 5
              },
              {
                "name": "plainer",
                "from": "handheld",
                "contact_shadows": false
              }
            ],
            "antialiasing": "fsr",
            "fsr_sharpness": 0.7,
            "smaa_search": 20,
            "anisotropy": 4,
            "shadow_atlas_size": 1024,
            "shadow_filter": "hard",
            "most_sun_cascades": 2,
            "probe_spread": 2,
            "screen_light": false,
            "screen_reflections": false,
            "fog_cell_pixels": 16,
            "focus_samples": 9,
            "blur_samples": 7,
            "glow_levels": 4,
            "glow_start": 2,
            "paper_white": 150,
            "peak": 600,
            "geometry_budget": 100000000,
            "geometry_per_frame": 3000000,
            "texture_budget": 200000000,
            "texture_per_frame": 4000000,
            "picture_layer_size": 512,
            "lamp_shadow_share": 0.8,
            "character_decal_size": 1024,
            "contact_shadow_steps": 16,
            "soft_shadow_samples": 32,
            "screen_light_slices": 3,
            "screen_light_steps": 6,
            "reflection_steps": 40,
            "subsurface_samples": 24,
            "sky_steps": 20,
            "detail_scale": 0.5,
            "draw_distance": 2,
            "occlusion_culling": false,
            "light_tiles": false,
            "shaders_by_kind": false,
            "reflection_probe_size": 128,
            "most_reflection_probes": 40,
            "probe_faces_per_frame": 2
          }
        }
        """;

    /// <summary>What a project's file says is kept as it was, and rows of presets are read and written.</summary>
    public static void Kept(Action<bool, string> check)
    {
        ReservedLayers(check);
        foreach (var text in (string[])
                 [
                     """{ "fluxion_project": 2 }""", """{ "fluxion_project": 2, "rendering_3d": { "quality": "low", "render_scale": 0.75, "most_shadowed_lights": 3 } }""",
                     """{ "fluxion_project": 2, "rendering_3d": { "contact_shadows": false, "made_when_asked": true, "of_another": 1 } }""", Everything,
                 ])
        {
            using var project = ProjectFile.FromText(text);
            var before = project.Text;
            project.Set(project.Settings<RenderingSettings3D>());
            check(project.Text == before, $"a project's 3D settings put back leave its file as it was: {project.Text}");
        }

        using (var project = ProjectFile.FromText("""{ "fluxion_project": 2 }"""))
        {
            project.Set(new RenderingSettings3D { Presets = [new("large", "", new() { ShadowAtlasSize = 8192, ShadowFilter = ShadowFilter3D.Hard })] });
            using var read = ProjectFile.FromText(project.Text);
            var row = read.Settings<RenderingSettings3D>().Presets[0];
            check(row is { Name: "large", From: "", Changes: { ShadowAtlasSize: 8192, ShadowFilter: ShadowFilter3D.Hard, RenderScale: null } }, $"a preset is read as it was written: {project.Text}");
        }

        foreach (var wrong in (string[])["""{ "from": "low" }""", """{ "name": "odd", "render_scael": 1 }""", """{ "name": "odd", "texture_budget": 1 }""", "3"])
        {
            using var project = ProjectFile.FromText($$"""{ "fluxion_project": 2, "rendering_3d": { "presets": [{{wrong}}] } }""");
            var said = Log.WarningCount;
            check(project.Settings<RenderingSettings3D>().Presets.Length == 0 && Log.WarningCount > said, $"a preset that is none is said and passed over: {wrong}");
        }
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        Reaching(graphics, files, path, check);
        Slanted(graphics, files, path, folder, check);
        if ((graphics.Device.Caps.Features & Features.Bindless) == 0) Layers(graphics, files, path, folder, check);
        FromPlugin(graphics, check);
        MovedWithinPixels(graphics, files, path, check);
    }

    /// <summary>Every setting of the file is the renderer's, and a second renderer's that draws for it.</summary>
    private static void Reaching(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var renderer = stage.Renderer;
        check(renderer.Preset == QualityPreset3D.Default && renderer is { PresetName: null, Quality: null, FsrSharpness: 0.2f, PictureLayerSize: 256, LampShadowShare: 0.5f, CharacterDecalSize: 512, ReflectionProbeSize: 64, MostReflectionProbes: 160, ProbeFacesPerFrame: 1, OcclusionCulling: true, LightTiles: true, ShadersByKind: true, TextureBudget: 0 },
              $"{path}: a renderer starts as it always did ({renderer.Preset})");
        using (var nothing = ProjectFile.FromText("""{ "fluxion_project": 2 }"""))
        {
            nothing.Settings<RenderingSettings3D>().ApplyTo(renderer);
            check(renderer.Preset == QualityPreset3D.Default && renderer.PresetName is null, $"{path}: and a project that says nothing leaves it so");
        }

        using var project = ProjectFile.FromText(Everything);
        var before = RenderingSettings3D.Of(renderer);
        project.Settings<RenderingSettings3D>().ApplyTo(renderer);
        before.ApplyTo(renderer);
        check(TextOf(RenderingSettings3D.Of(renderer)) == TextOf(before) && renderer.Preset == QualityPreset3D.Default, $"{path}: what a renderer was is given back to it, whatever a project said since");
        project.Settings<RenderingSettings3D>().ApplyTo(renderer);
        check(LeftOutOf(RenderingSettings3D.Of(renderer)) is [], $"{path}: and nothing is left out of it: {string.Join(", ", LeftOutOf(RenderingSettings3D.Of(renderer)))}");
        var expected = QualityPreset3D.Of(Quality3D.Medium) with
        {
            RenderScale = 0.5f, MostShadowedLights = 5, SmaaSearch = 20, Anisotropy = 4, ShadowAtlasSize = 1024, ShadowFilter = ShadowFilter3D.Hard, MostSunCascades = 2,
            ProbeSpread = 2, ScreenLight = false, ScreenReflections = false, FogCellPixels = 16, FocusSamples = 9, BlurSamples = 7, GlowLevels = 4, GlowStart = 2,
            ContactShadowSteps = 16, SoftShadowSamples = 32, ScreenLightSlices = 3, ScreenLightSteps = 6, ReflectionSteps = 40, SubsurfaceSamples = 24, SkySteps = 20,
            DetailScale = 0.5f, DrawDistance = 2,
        };
        check(renderer.Preset == expected && renderer.PresetName == "handheld" && renderer.Quality is null, $"{path}: the project's preset is used and its other settings over it ({renderer.Preset})");
        check(renderer is { Antialiasing: Antialiasing3D.Fsr, FsrSharpness: 0.7f, PaperWhite: 150, Peak: 600, GeometryBudget: 100_000_000, GeometryPerFrame: 3_000_000,
                            TextureBudget: 200_000_000, TexturePerFrame: 4_000_000, PictureLayerSize: 512, LampShadowShare: 0.8f, CharacterDecalSize: 1024, ReflectionProbeSize: 128, MostReflectionProbes: 40, ProbeFacesPerFrame: 2, ShadowAtlasSize: 1024,
                            OcclusionCulling: false, LightTiles: false, ShadersByKind: false }, $"{path}: and what no preset holds");
        check(renderer.Presets["plainer"] == QualityPreset3D.Of(Quality3D.Medium) with { RenderScale = 0.5f, MostShadowedLights = 5, ContactShadows = false },
              $"{path}: a preset of the project's may begin with another of its own");
        renderer.Use("plainer");
        check(!renderer.ContactShadows && renderer.Presets.Names.SequenceEqual(["low", "medium", "high", "ultra", "vr", "handheld", "plainer"]), $"{path}: and the game uses any by its name");
        renderer.Quality = Quality3D.Low;
        check(renderer.Preset == QualityPreset3D.Of(Quality3D.Low) && renderer.PresetName == "low", $"{path}: a quality is the preset of its name");
        renderer.Use(renderer.Preset with { Anisotropy = 99, RenderScale = 0, ShadowAtlasSize = 1500, FogCellPixels = 5, ReflectionSteps = 9999, SubsurfaceSamples = 0 });
        check(renderer is { Anisotropy: 16, RenderScale: 0.25f, ShadowAtlasSize: 2048, FogCellPixels: 8, ReflectionSteps: 512, SubsurfaceSamples: 4 }, $"{path}: what cannot be is the nearest that can");

        using var unknown = ProjectFile.FromText("""{ "fluxion_project": 2, "rendering_3d": { "quality": "nowhere", "glow_levels": 2 } }""");
        var said = Log.WarningCount;
        unknown.Settings<RenderingSettings3D>().ApplyTo(renderer);
        check(Log.WarningCount == said + 1 && renderer is { GlowLevels: 2, ShadowAtlasSize: 2048 }, $"{path}: a preset there is none of is said, and the rest is set");
    }

    private static string TextOf(RenderingSettings3D settings)
    {
        using var project = ProjectFile.FromText("""{ "fluxion_project": 2 }""");
        project.Set(settings);
        return project.Text;
    }

    /// <summary>The fields that say nothing, but for those that are no setting of a renderer.</summary>
    private static string[] LeftOutOf(RenderingSettings3D settings)
    {
        using var said = System.Text.Json.JsonDocument.Parse(TextOf(settings));
        return [.. SettingsCatalog.Find(typeof(RenderingSettings3D))!.Fields.Where(field => !said.RootElement.GetProperty("rendering_3d").TryGetProperty(field.Key, out _)).Select(field => field.Name)
            .Except([nameof(RenderingSettings3D.Quality), nameof(RenderingSettings3D.Presets), nameof(RenderingSettings3D.MadeWhenAsked)])];
    }

    /// <summary>A project that names a layer the renderer has a use for is told, and an inspector shows it by the engine's name.</summary>
    private static void ReservedLayers(Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-3d-reserved-layers");
        Directory.CreateDirectory(folder);
        var names = Enumerable.Range(1, LayerList.MaxLayers).Select(layer => layer == LayerNames.OwnEyesLayer + 1 ? "\"minimap\"" : "\"\"");
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), $$"""{ "fluxion_project": 2, "layer_names": { "render_3d": [{{string.Join(',', names)}}] } }""");
        var said = Log.WarningCount;
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"], ShowConsole = false,
        });
        check(Log.WarningCount == said + 1 && application.Plugins.TryGetService<Graphics3D>(out _), "a project that calls the renderer's own layer something is told");
        var hints = SettingsCatalog.Find(typeof(LayerNames))!.Fields.Single(field => field.Name == nameof(LayerNames.Render3D)).Hints;
        var reserved = hints.All.OfType<ReservedLayerAttribute>().ToArray();
        check(reserved.Length == 2 && reserved.All(hint => hint.Name.Length > 0) && (1u << reserved[0].Layer, 1u << reserved[1].Layer) == (RenderLayers3D.OwnEyes, RenderLayers3D.OthersEyes),
              "and the project's list of layers says which they are");
    }

    private const int Side = 1024;

    /// <summary>A picture of bars <paramref name="barTexels"/> wide, dark and light in turns, on a box shown without light.</summary>
    private static Stage Barred(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, int barTexels, Vector3 size, bool lengthways)
    {
        var stage = new Stage(graphics, files, path);
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < Side * Side; at++)
        {
            var isLight = (lengthways ? at % Side : at / Side) / barTexels % 2 == 0;
            texels.AsSpan(at * 4, 3).Fill((byte)(isLight ? 255 : 0));
            texels[at * 4 + 3] = 255;
        }
        var look = stage.Resources.Add("barred", new Material { Name = "barred", Picture = stage.Resources.Add("bars", Picture.FromRgba(Side, Side, texels)) });
        stage.Place(stage.Mesh("board", Mesh3D.Box(size, look)), Vector3.Zero);
        return stage;
    }

    /// <summary>How far each pixel is from its neighbour across, on average over the rows from <paramref name="from"/> to
    /// <paramref name="to"/>, shares of the picture's height.</summary>
    private static double Contrast(byte[] picture, GraphicsDevice graphics, float from, float to)
    {
        var (sum, count) = (0L, 0);
        for (var row = (int)(from * graphics.Height); row < (int)(to * graphics.Height); row++)
            for (var column = (int)graphics.Width / 3; column < graphics.Width * 2 / 3; column++, count++)
                sum += Math.Abs(picture[(row * (int)graphics.Width + column) * 4] - picture[(row * (int)graphics.Width + column + 1) * 4]);
        return (double)sum / count;
    }

    private static void Save(byte[] picture, GraphicsDevice graphics, string folder, string name) =>
        File.WriteAllBytes(Path.Combine(folder, $"settings-{graphics.Device.Backend}-{name}.png"), Fluxion.Image.Image.EncodePng(picture, (int)graphics.Width, (int)graphics.Height));

    /// <summary>A floor's lines stay apart towards the horizon the more texels are read along the slant.</summary>
    private static void Slanted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        const float Far = 0.52f, Middle = 0.62f;
        using var stage = Barred(graphics, files, path, 8, new Vector3(20, 0.1f, 20), lengthways: true);
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 1, 9);
        var before = 0.0;
        foreach (var anisotropy in (int[])[1, 4, 16])
        {
            stage.Renderer.Anisotropy = anisotropy;
            var picture = stage.Draw(2);
            Save(picture, graphics, folder, $"anisotropy-{anisotropy}");
            var contrast = Contrast(picture, graphics, Far, Middle);
            Console.WriteLine($"  {path}: an anisotropy of {anisotropy}: {contrast:F2} from a pixel to the next");
            check(Limit.Above(contrast, before), $"{path}: lines on a floor stay apart farther off with an anisotropy of {anisotropy}");
            before = contrast;
        }
        stage.Renderer.Anisotropy = QualityPreset3D.Default.Anisotropy;
        var usual = stage.Draw(2);
        using var untouched = Barred(graphics, files, path, 8, new Vector3(20, 0.1f, 20), lengthways: true);
        untouched.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 1, 9);
        check(usual.AsSpan().SequenceEqual(untouched.Draw(2)), $"{path}: set back, the picture is as a renderer nothing was set on draws it");
    }

    /// <summary>Without a picture table, how fine a picture is follows the layers' side, changed while it is drawn too.</summary>
    private static void Layers(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        // Bars of three texels in a thousand: a quarter of the picture's side cannot hold them.
        using var stage = Barred(graphics, files, path, 3, new Vector3(6, 6, 0.1f), lengthways: true);
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, 1.2f);
        var coarse = stage.Draw(2);
        stage.Renderer.PictureLayerSize = Side;
        var fine = stage.Draw(2);
        Save(coarse, graphics, folder, "layers-256");
        Save(fine, graphics, folder, "layers-1024");
        var (coarseContrast, fineContrast) = (Contrast(coarse, graphics, 0.4f, 0.6f), Contrast(fine, graphics, 0.4f, 0.6f));
        check(Limit.Above(fineContrast, coarseContrast * 2), $"{path}: larger layers show what a picture has finer ({fineContrast:F1} against {coarseContrast:F1})");
        var late = stage.Resources.Add("late", new Material { Name = "late", Picture = stage.Resources.Add("late", Picture.Solid(0, 200, 0)) });
        stage.Place(stage.Mesh("late", Mesh3D.Box(new Vector3(0.2f), late)), new Vector3(0, 0, 0.2f));
        check(Pictures.Near(Pictures.At(stage.Draw(2), graphics.Width, ((int)graphics.Width / 2, (int)graphics.Height / 2)), 0, 200, 0), $"{path}: and one that comes after is drawn at that size too");
        stage.Renderer.PictureLayerSize = MaterialTable.DefaultLayerSide;
        check(Limit.Below(Contrast(stage.Draw(2), graphics, 0.7f, 0.8f), coarseContrast * 2), $"{path}: and set back they are as they were");
    }

    private sealed class Empty : GameState;

    /// <summary>A plugin adds a preset, and the project's file names it.</summary>
    private static void FromPlugin(GraphicsDevice graphics, Action<bool, string> check)
    {
        const string Plugin = nameof(HandheldPresets);
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-3d-plugin-preset");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"rendering_3d":{"quality":"small screens","blur_samples":6},"layer_names":{"render_3d":["world"]}}""");
        var said = Log.WarningCount;
        using var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, GraphicsBackend = graphics.Device.Backend, SoftwareCapture = graphics.Device.Backend != Backend.Vulkan,
            CapturePath = Path.Combine(folder, "frame.png"), Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
            Plugins = ["Renderer3D", Plugin], ShowConsole = false,
        });
        application.SetState(new Empty());
        var renderer = application.Plugins.Service<Graphics3D>().Renderer!;
        check(renderer is { PresetName: HandheldPresets.HandheldPresetsService.Preset, GlowLevels: HandheldPresets.HandheldPresetsService.GlowLevels, BlurSamples: 6, ShadowAtlasSize: 2048 } && Log.WarningCount == said, $"the project uses a preset a plugin adds ({renderer.PresetName}, {renderer.Preset})");
    }
}
