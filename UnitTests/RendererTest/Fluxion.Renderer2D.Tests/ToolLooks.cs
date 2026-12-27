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
        seen.Tool = null;
        check(Middle() is (255, 0, 0), "and the picture goes back to the camera");
        foreach (var made in (Entity[])[camera, here, far]) made.Despawn();
    }
}
