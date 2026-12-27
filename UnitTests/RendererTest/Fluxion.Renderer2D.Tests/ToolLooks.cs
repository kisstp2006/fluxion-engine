// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;

/// <summary>A tool that looks elsewhere in a running world than its camera does: the picture follows it, the game notices nothing.</summary>
static class ToolLooks
{
    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var world = application.State!.World;
        var camera = world.Spawn(Transform2D.At(0, 0), new Camera2D());
        var here = world.Spawn(Transform2D.At(0, 0), new Sprite2D { Width = 40, Height = 40, Tint = Color.Red });
        var far = world.Spawn(Transform2D.At(5000, 3000), new Sprite2D { Width = 40, Height = 40, Tint = Color.Green });
        (int, int, int) Middle()
        {
            application.RunFrame();
            var pixels = graphics.ReadPixels();
            var at = (int)((graphics.Height / 2 * graphics.Width + graphics.Width / 2) * 4);
            return (pixels[at], pixels[at + 1], pixels[at + 2]);
        }
        var scene = world.Module<Scene2D>();
        var seen = world.Module<Viewpoint2D>();
        check(Middle() is (255, 0, 0), "the camera shows what it looks at");
        var (view, pointer) = (scene.View, scene.PointerInWorld);
        seen.Tool = new ToolView2D(new Vector2(5000, 3000), Zoom: 2, Rotation: 0.5f);
        check(Middle() is (0, 255, 0), "a tool that looks elsewhere has the picture show that");
        check(scene.View == view && scene.PointerInWorld == pointer && seen.TryFind(out var middle) && middle == Vector2.Zero && seen.MiddleShown == Vector2.Zero,
              "and the game is told of nothing but its own camera");
        camera.Get<Camera2D>().Value.CullMask = 5;
        check(scene.ShownOn(scene.Width, scene.Height) is { X: 5000, Y: 3000, ZoomX: 2, Rotation: 0.5f, CullMask: 5 }, "what is shown can be asked, to pick in it, and is of the layers the camera sees");
        PicturedThings(world, scene, seen, far, check);
        seen.Tool = null;
        check(Middle() is (255, 0, 0), "and the picture goes back to the camera");
        foreach (var made in (Entity[])[camera, here, far]) made.Despawn();
    }

    /// <summary>What a tool finds in the picture that it looks at.</summary>
    private static void PicturedThings(GameWorld world, Scene2D scene, Viewpoint2D seen, Entity far, Action<bool, string> check)
    {
        var things = seen.Things!;
        var middle = new Vector2(scene.Width, scene.Height) / 2;
        List<SeenThing> met = [];
        things.At(middle, met);
        check(things.Ready(middle).IsCompleted && met is [{ Thing: var thing }] && thing == far, $"what is in the picture's middle is found there: {met.Count}");
        met.Clear();
        things.At(middle + new Vector2(200, 0), met);
        check(met.Count == 0, "and nothing beside it");
        List<(Vector2 From, Vector2 To)> edges = [];
        things.EdgesOf(far, edges);
        check(edges.Count == 4 && edges.All(edge => MathF.Abs(Vector2.Distance(edge.From, edge.To) - 80) < 0.1f && MathF.Abs(Vector2.Distance(edge.From, middle) - 40 * MathF.Sqrt(2)) < 0.1f), "its edges are where it is drawn, as large and turned as that");
        var holder = world.Spawn(Transform2D.At(0, 0));
        far.SetParent(holder);
        edges.Clear();
        things.EdgesOf(holder, edges);
        check(edges.Count == 4, "one that has nothing to see is framed by what hangs from it");
        far.SetParent(Entity.None);
        holder.Despawn();
        edges.Clear();
        things.EdgesOf(holder, edges);
        check(edges.Count == 0, "and one that is gone by nothing");
    }
}
