// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.World;
using Fluxion.Renderer2D;

/// <summary>Frames of uneven sizes that stand on one point, and a file of them that changes while it is played.</summary>
static class FramesOnTheirFeet
{
    private const float Near = 1e-4f;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Plugins.Service<Graphics2D>();
        var folder = application.Files.ProjectRoot;
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "figures.png"), Fluxion.Image.Image.EncodePng(new byte[32 * 16 * 4], 32, 16));
        var picture = application.Files.Assets.EnsureId("res://figures.png");
        string TextOf(string second) => $$"""
            { "fluxion_frames": 2, "animations": [ { "name": "walk", "speed": 8, "frames": [
              { "texture": "{{picture}}", "region": [0, 0, 10, 16], "foot": [4, 16] },
              { "texture": "{{picture}}", {{second}} } ] } ] }
            """;
        var file = Path.Combine(folder, "figures.frames");
        File.WriteAllText(file, TextOf("\"region\": [10, 4, 20, 12], \"foot\": [15, 12]"));
        var id = graphics.SpriteFrames.Load(application.Files.Assets.EnsureId("res://figures.frames"));
        check(graphics.SpriteFrames.Get(id)!.Animations[0].Frames[1].Foot == new Vector2(15, 12), "a frame says where it stands");
        var written = Encoding.UTF8.GetString(SpriteFramesFile.Write(graphics.SpriteFrames.Get(id)!, graphics.Textures));
        check(SpriteFramesFile.Read(Encoding.UTF8.GetBytes(written), "again", graphics.Textures).Animations[0].Frames.SequenceEqual(graphics.SpriteFrames.Get(id)!.Animations[0].Frames), "and is written with it: " + written);

        application.SetState(new Empty());
        var world = application.State!.World;
        var figure = world.Spawn(Transform2D.At(100, 50), new Sprite2D(), new AnimatedSprite2D { SpriteFrames = id });
        // Where the pixel of the sheet that a figure stands on is in the world.
        Vector2 Stands(Vector2 foot, bool flipped)
        {
            ref var animated = ref figure.Get<AnimatedSprite2D>().Value;
            animated.FlipX = flipped;
            application.RunFrame();
            var sprite = figure.Get<Sprite2D>().Value;
            var across = flipped ? sprite.Width - foot.X : foot.X;
            return new Vector2(100, 50) + new Vector2(across - sprite.PivotX * sprite.Width, foot.Y - sprite.PivotY * sprite.Height);
        }
        foreach (var flipped in (bool[])[false, true])
            foreach (var (frame, foot) in ((int, Vector2)[])[(0, new(4, 16)), (1, new(15, 12))])
            {
                figure.Get<AnimatedSprite2D>().Value.Frame = frame;
                var stands = Stands(foot, flipped);
                check(Vector2.Distance(stands, new(100, 50)) < Near, $"frame {frame} stands where the figure is{(flipped ? ", mirrored too" : "")}: {stands}");
            }

        using (var still = application.MakeStillWorld())
        {
            var resting = still.Spawn(Transform2D.At(0, 0), new Sprite2D(), new AnimatedSprite2D { SpriteFrames = id, Frame = 7 });
            still.Look();
            check(resting.Get<Sprite2D>().Value.Width == 20 && resting.Get<AnimatedSprite2D>().Value.Frame == 7, "a frame past the last shows the last where nothing runs, and is kept");
        }

        // Read again: what plays it goes on with what is in the file by now, and a broken one leaves what was there.
        var held = graphics.Textures.Count;
        File.WriteAllText(file, TextOf("\"region\": [10, 4, 22, 12]"));
        application.Resources.Reload(["res://figures.frames"]);
        application.Resources.FinishAll();
        check(graphics.SpriteFrames.Get(id)!.Animations[0].Frames[1] is { Width: 22, Foot: null } && graphics.Textures.Count == held, "a changed file is played as it is now, with no picture held twice");
        File.WriteAllText(file, "{ broken");
        application.Resources.Reload(["res://figures.frames"]);
        application.Resources.FinishAll();
        check(graphics.SpriteFrames.Get(id)!.Animations is [{ Frames.Count: 2 }], "a broken file leaves what was there");
    }
}
