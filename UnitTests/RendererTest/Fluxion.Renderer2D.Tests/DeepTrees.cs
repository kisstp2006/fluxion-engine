// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>What hangs at the end of a long chain, as a rope's last link does: drawn, picked and hit where it is.</summary>
static class DeepTrees
{
    private const uint Width = 320, Height = 64;
    private const int Links = 300;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var service = application.Plugins.Service<Graphics2D>();
        var world = new GameWorld(new FrameTime(1f / 60));
        world.ModuleOrAdd<Scene2D>().ClearColor = Color.Black;
        var body = world.Spawn(Transform2D.At(0, 32), new RigidBody2D { Kind = BodyKind2D.Kinematic });
        var end = Rope(world, body, Links);
        end.Add(new Sprite2D { Width = 10, Height = 10, Tint = Color.Green });
        end.Add(new Collider2D());
        var still = Rope(world, world.Spawn(Transform2D.At(0, 500)), Links);
        still.Add(new Collider2D { Extents = new Vector2(5) });

        check(world.ModuleOrAdd<Transforms2D>().TryWorldTransform(end.Id, out var placed) && placed.X == Links && placed.Y == 32, $"the end of a rope of {Links} links is where they lead: {placed.X}");
        var picture = graphics.CreatePicture(Width, Height, "a rope");
        try
        {
            service.Renderer!.Render(world, View2D.Screen(Width, Height), new RenderTarget(default, picture, Width, Height, Color4.Black));
            var pixels = new byte[Width * Height * 4];
            graphics.Device.ReadTexture(picture, pixels);
            if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
                File.WriteAllBytes(Path.Combine(folder, "rope-2d.png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
            var at = (int)(32 * Width + Links) * 4;
            check(pixels[at] == 0 && pixels[at + 1] == 255, $"and is drawn there: {pixels[at]}, {pixels[at + 1]}, {pixels[at + 2]}");
        }
        finally { graphics.Device.Destroy(picture); }

        var physics = world.ModuleOrAdd<PhysicsWorld2D>();
        physics.Sync();
        check(physics.ObjectOf(end.Id) == body.Id && physics.CastRay(new Vector2(Links, 0), new Vector2(Links, 100)) is { } hit && hit.Body == body.Id && hit.Collider == end.Id,
              "a ray meets it, and names the body it hangs from");
        check(physics.CastRay(new Vector2(Links, 450), new Vector2(Links, 550)) is { } met && met.Body == still.Id, "and one that hangs from no body is one of its own");
        for (var time = 0; time < 2; time++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            body.Get<Transform2D>().Value.X += 1;
            physics.Sync();
            check(time == 0 || GC.GetAllocatedBytesForCurrentThread() == before, "nor does it take memory each time it is looked at");
        }
    }

    private static Entity Rope(GameWorld world, Entity from, int links)
    {
        for (var link = 0; link < links; link++)
        {
            var next = world.Spawn(Transform2D.At(1, 0));
            next.SetParent(from);
            from = next;
        }
        return from;
    }
}
