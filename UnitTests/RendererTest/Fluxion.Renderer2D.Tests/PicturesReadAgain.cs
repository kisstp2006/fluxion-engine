// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>Pictures of one colour, written as a side's length and the three parts of it.</summary>
public sealed class PlainPictures : PictureFormat
{
    public override IReadOnlyList<string> Endings => [".plain"];

    public override Fluxion.Image.DecodedImage Decode(ReadOnlySpan<byte> file)
    {
        var words = Encoding.UTF8.GetString(file).Split(' ');
        var side = int.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture);
        var pixels = new byte[side * side * 4];
        for (var at = 0; at < pixels.Length; at++) pixels[at] = at % 4 == 3 ? byte.MaxValue : byte.Parse(words[1 + at % 4], System.Globalization.CultureInfo.InvariantCulture);
        return new(side, side, pixels);
    }
}

/// <summary>How a picture's own file says it is brought in, and pictures that change while they are drawn.</summary>
static class PicturesReadAgain
{
    private const int Side = 8, LargeSide = 4096, ManyTimes = 100;
    private const uint Width = 64, Height = 64;
    private const int LargeTurns = 4;
    /// <summary>In milliseconds: a frame at sixty a second.</summary>
    private const double LongestFrame = 16;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var (textures, resources, files) = (service.Textures, application.Resources, application.Files);
        var folder = files.ProjectRoot;
        string PathOf(string name) => Path.Combine(folder, name);
        void Paint(string name, int side, Color color) => File.WriteAllBytes(PathOf(name), PictureOf(side, color));
        void Reload(string name)
        {
            resources.Reload([$"res://{name}"]);
            resources.FinishAll();
        }

        // What a picture's .import says, between what the scene says and what the project does.
        Paint("changing.png", Side, Color.Red);
        var id = files.Assets.EnsureId("res://changing.png");
        File.WriteAllText(PathOf("changing.png.import"), """{ "filter": "nearest", "wrap": "mirror" }""");
        var usual = textures.Load(id);
        var told = textures.Load(id, TextureFilter.Linear, TextureWrap.Repeat);
        check(textures.ReadingOf(usual) == (TextureFilter.Nearest, TextureWrap.Mirror) && textures.ReadingOf(told) == (TextureFilter.Linear, TextureWrap.Repeat),
              $"a picture is read as its import says, unless who loads it does: {textures.ReadingOf(usual)} {textures.ReadingOf(told)}");
        application.SetState(new Empty());
        var scene = application.State!.World;
        scene.Spawn(Transform2D.At(0, 0), Sprite2D.Of(usual)).Name = "usual";
        scene.Spawn(Transform2D.At(0, 0), Sprite2D.Of(told)).Name = "told";
        var saved = Encoding.UTF8.GetString(Scene.Save(scene, new SceneSaveOptions { Resources = resources }));
        check(!saved.Contains("nearest") && !saved.Contains("mirror") && saved.Contains("linear") && saved.Contains("repeat"), "a scene does not say again what the import says: " + saved);

        OnePictureOnce(service, id, usual, graphics, check);

        // Changed on the disk: the same id shows it.
        var world = new GameWorld(new Fluxion.Core.Time.FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>().ClearColor = Color.Blue;
        world.Spawn(Transform2D.At(32, 32), new Sprite2D { Texture = usual, Width = 32, Height = 32 }).Name = "shown";
        var picture = graphics.CreatePicture(Width, Height, "read again");
        var pixels = new byte[Width * Height * 4];
        (byte, byte, byte) Shown()
        {
            service.Renderer!.Render(world, View2D.Screen(Width, Height), new RenderTarget(default, picture, Width, Height, Color4.Black));
            graphics.Device.ReadTexture(picture, pixels);
            var middle = (int)((Height / 2 * Width + Width / 2) * 4);
            return (pixels[middle], pixels[middle + 1], pixels[middle + 2]);
        }
        double LongestWhileReading(Color color)
        {
            Paint("large.png", LargeSide, color);
            resources.Reload(["res://large.png"]);
            var (longest, frames) = (0.0, 0);
            var started = Stopwatch.GetTimestamp();
            while (resources.IsReloading && Stopwatch.GetElapsedTime(started).TotalSeconds < 15)
            {
                var began = Stopwatch.GetTimestamp();
                resources.Update();
                var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
                if (took > longest) longest = took;
                if (took > 0.05) frames++;
                Shown();
                Thread.Sleep(1);
            }
            check(!resources.IsReloading, "a large picture is read again to its end");
            Console.WriteLine($"a {LargeSide} x {LargeSide} picture read again: {longest:F2} ms the longest of {frames} frames, there after {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");
            return longest;
        }
        try
        {
            check(Shown() is (255, 0, 0), $"drawn at first {Shown()}");
            Paint("changing.png", Side * 2, Color.Green);
            File.WriteAllText(PathOf("changing.png.import"), """{ "wrap": "repeat" }""");
            Reload("changing.png");
            check(Shown() is (0, 255, 0) && textures.SizeOf(usual) == (Side * 2, Side * 2) && textures.SizeOf(told) == (Side * 2, Side * 2), $"the same ids show what the file is now {Shown()}");
            check(textures.ReadingOf(usual) == (TextureFilter.Linear, TextureWrap.Repeat) && textures.ReadingOf(told) == (TextureFilter.Linear, TextureWrap.Repeat), "and are read as its import says now");
            File.WriteAllText(PathOf("changing.png"), "no picture");
            Reload("changing.png");
            check(Shown() is (0, 255, 0), $"a broken file leaves the old {Shown()}");
            File.Delete(PathOf("changing.png"));
            Reload("changing.png");
            check(Shown() is (0, 255, 0), $"and so does one that is gone {Shown()}");

            // A picture that was not there is drawn once it is.
            Paint("late.png", Side, Color.Red);
            var lateId = files.Assets.EnsureId("res://late.png");
            File.Delete(PathOf("late.png"));
            var late = textures.LoadNamed(lateId, null, null);
            var white = textures.SizeOf(late);
            Paint("late.png", Side, Color.Red);
            Reload("late.png");
            check(white == (1, 1) && textures.SizeOf(late) == (Side, Side), "white until then, and the same id after");

            // A kind of files that only the game reads.
            File.WriteAllText(PathOf("grass.plain"), "8 0 255 0");
            var grass = textures.Load(files.Assets.EnsureId("res://grass.plain"));
            world.FindByName("shown").Get<Sprite2D>().Value.Texture = grass;
            check(Shown() is (0, 255, 0) && textures.SizeOf(grass) == (Side, Side), $"a picture of the game's own kind is drawn {Shown()}");
            using (var ahead = textures.DecodeAhead("4 0 0 255"u8.ToArray(), "res://sky.plain"))
                check(ahead is { Width: 4, Height: 4 } && ahead.Rgba[..4].SequenceEqual((ReadOnlySpan<byte>)[0, 0, 255, 255]) && ahead.Rgba.Length == 4 * 4 * 4, "and decoded before a scene opens");
            check(textures.DecodeAhead("no size"u8.ToArray(), "res://sky.plain") is null && textures.WaitingAhead == (0, 0), "or left where it cannot be");
            check(resources.EndingsOf(typeof(TextureId)).Contains(".plain"), "and offered as a texture");
            File.WriteAllText(PathOf("grass.plain"), "8 255 0 0");
            Reload("grass.plain");
            check(Shown() is (255, 0, 0), $"and read again as any {Shown()}");
            world.FindByName("shown").Get<Sprite2D>().Value.Texture = usual;

            // Many times, and the graphics card holds what it held.
            Paint("changing.png", 512, Color.Red);
            Reload("changing.png");
            Shown();
            var held = GraphicsMemory.Used();
            for (var time = 0; time < ManyTimes; time++)
            {
                files.Lay("res://changing.png", time % 2 == 0 ? GreenPicture : RedPicture);
                Reload("changing.png");
                Shown();
            }
            check(Shown() is (255, 0, 0), $"the last of a hundred is shown {Shown()}");
            for (var frame = 0; frame < 4; frame++) Shown();
            var grown = GraphicsMemory.Used() - held;
            Console.WriteLine($"a hundred changes of a picture: {grown / 1024} KB more on the graphics card, of {held / 1024} KB");
            // Windows does not count what Direct3D 11 draws on the processor. Each change left there would be a hundred times a picture.
            check(held == 0 || grown < 512 * 512 * 4 * 16, $"a hundred changes leave no more on the graphics card than before: {grown / 1024} KB more, of {held / 1024} KB");
            check(textures.Count < 100, "nor in the table");
            files.Lay("res://changing.png", null);

            // A large one is taken a bit each frame. What another program holds up is not the reading's: the best of a few turns counts.
            Paint("large.png", LargeSide, Color.Red);
            var large = textures.Load(files.Assets.EnsureId("res://large.png"));
            for (var frame = 0; frame < 3; frame++) Shown();
            var longest = double.MaxValue;
            for (var turn = 0; turn < LargeTurns && longest >= LongestFrame; turn++) longest = Math.Min(longest, LongestWhileReading(turn % 2 == 0 ? Color.Green : Color.Red));
            check(longest < LongestFrame, $"a large picture never holds a frame up: {longest:F1} ms");
            textures.Release(large);
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }

    /// <summary>A picture asked for with and without its usual reading named is one on the card and one draw, and what the game paints
    /// is seen by those alone who loaded it so.</summary>
    private static void OnePictureOnce(Graphics2D service, AssetId id, TextureId usual, GraphicsDevice graphics, Action<bool, string> check)
    {
        const int Sprites = 10;
        var textures = service.Textures;
        var named = textures.Load(id, TextureFilter.Nearest, TextureWrap.Mirror);
        check(textures.TextureOf(named) == textures.TextureOf(usual) && textures.ReadingOf(named) == textures.ReadingOf(usual), "a picture is on the graphics card once, however it is asked for");
        var world = new GameWorld(new Fluxion.Core.Time.FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>();
        for (var at = 0; at < Sprites; at++) world.Spawn(Transform2D.At(at, at), new Sprite2D { Texture = at % 2 == 0 ? usual : named, Width = 4, Height = 4, SortOrder = at });
        var target = graphics.CreatePicture(Width, Height, "drawn as one");
        int Draws()
        {
            service.Renderer!.Render(world, View2D.Screen(Width, Height), new RenderTarget(default, target, Width, Height, Color4.Black));
            return (int)service.Renderer.Stats.DrawCalls;
        }
        try
        {
            check(Draws() == 1, $"and all that show it are one draw: {Draws()}");
            textures.Release(named);
            check(!textures.TextureOf(usual).IsNone && Draws() > 0, "it stays while one of them holds it");
            named = textures.Load(id, TextureFilter.Nearest, TextureWrap.Mirror);
            textures.Write(named, new byte[Side * Side * 4]);
            check(textures.TextureOf(named) != textures.TextureOf(usual), "what the game paints is seen by those alone who loaded it so");
        }
        finally
        {
            graphics.Device.Destroy(target);
            textures.Release(named);
        }
    }

    private static readonly byte[] GreenPicture = PictureOf(512, Color.Green), RedPicture = PictureOf(512, Color.Red);

    private static byte[] PictureOf(int side, Color color)
    {
        var pixels = new byte[side * side * 4];
        var texel = MemoryMarshal.Cast<byte, uint>(pixels.AsSpan());
        texel.Fill((uint)(color.R * 255) | (uint)(color.G * 255) << 8 | (uint)(color.B * 255) << 16 | 0xFF000000);
        return Fluxion.Image.Image.EncodePng(pixels, side, side);
    }
}
