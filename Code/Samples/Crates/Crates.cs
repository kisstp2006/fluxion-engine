// SPDX-License-Identifier: MIT OR Apache-2.0
// Rigid bodies: a floor, a ramp, a pile of crates, a ball on a rod, and a basket that counts what falls into it.
//
// Left click drops a crate where the pointer is, right click a ball. Space throws everything up. F3 shows what the
// physics sees, F11 fills the screen, Escape leaves.
//
// Nothing here makes a body. Every entity says what it is - a RigidBody2D to fall, a Collider2D for its shape - and
// the engine makes the bodies and writes where they went back into their transforms. The walls and the ramp have a
// collider and no body, which makes each a static body of its own; the colliders have no size, which makes each the
// size of its sprite. Writing a velocity into a RigidBody2D from a fixed system moves it. The basket is a sensor,
// which pushes nothing and is still heard: what came in and what left come back as entities, and the count over it is
// the difference. The ball swinging on the left hangs from a pin by a distance joint, made from the two bodies once
// they are synced; the red line is a ray, stopped at whatever crosses it first.
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Physics;
using Fluxion.Platform;
using Fluxion.Plugins.DebugDraw;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;
using DebugColor = Fluxion.DebugDraw.Color;

namespace Fluxion.Samples.Crates;

internal static class Rules
{
    public const float FieldWidth = 960, FieldHeight = 540;
    public const float CrateSize = 36, CrateFriction = 0.7f, BallSize = 26, LaserY = 460, LaserInset = 24;
    /// <summary>A hundred pixels to the metre, falling as things do on Earth: the engine's default is a gentler 98.</summary>
    public const float Gravity = 981;
    /// <summary>How hard space throws a body up, in pixels a second.</summary>
    public const float Throw = 650;
    public const int PyramidRows = 5;
    public const float PyramidLeft = 520, CrateGap = 2, FloorThickness = 20;
    /// <summary>The hanging ball: where its rod is pinned, and where it is let go.</summary>
    public static readonly Vector2 Pin = new(200, 90), Hanging = new(340, 90);
    public const float PinSize = 10;
    public const float LaserWidth = 2, HitCross = 8;
    public const int DiscSize = 64;
    public const string BasketName = "basket", CounterName = "count";
}

internal static class Theme
{
    public static readonly Color Background = Color.Hex(0x11151C);
    public static readonly Color Wall = Color.Hex(0x2B3442);
    public static readonly Color Crate = Color.Oklch(0.74f, 0.12f, 65);
    public static readonly Color Ball = Color.Oklch(0.76f, 0.12f, 235);
    public static readonly Color Basket = Color.Hexa(0x7FD1AE30);
    public static readonly Color Text = Color.Hex(0xC9D3DF);
}

/// <summary>What the basket has in it.</summary>
[Component(Name = "Crates.Basket", SnakeCaseFields = true)]
public struct Basket
{
    public uint Inside;
}

/// <summary>The floor, the walls, the ramp, the pile, the pendulum and the basket.</summary>
public sealed class CratesGame(bool showViews) : GameState
{
    private TextureId _disc;

    protected override void OnActivated()
    {
        var scene = World.Module<Scene2D>();
        scene.ClearColor = Theme.Background;
        var physics = World.ModuleOrAdd<PhysicsWorld2D>();
        physics.Gravity = new Vector2(0, Rules.Gravity);
        var debug = World.ModuleOrAdd<DebugDrawing>();
        if (showViews) ShowViews(debug, true);

        World.Spawn(Transform2D.At(Rules.FieldWidth / 2, Rules.FieldHeight / 2), Camera2D.Fitting(Rules.FieldWidth, Rules.FieldHeight));
        _disc = Disc(scene.Textures);

        Wall(Rules.FieldWidth / 2, Rules.FieldHeight - 10, Rules.FieldWidth, Rules.FloorThickness, 0);
        Wall(10, Rules.FieldHeight / 2, 20, Rules.FieldHeight, 0);
        Wall(Rules.FieldWidth - 10, Rules.FieldHeight / 2, 20, Rules.FieldHeight, 0);
        Wall(330, 380, 300, 16, 0.3f);

        World.Spawn(Transform2D.At(820, 460), Sprite2D.Solid(Theme.Basket, 200, 140), new Collider2D { Sensor = true }, new Basket()).Name = Rules.BasketName;

        for (var row = 0; row < Rules.PyramidRows; row++)
            for (var column = 0; column < Rules.PyramidRows - row; column++)
                Crate(Rules.PyramidLeft + (column + row / 2f) * (Rules.CrateSize + Rules.CrateGap),
                    Rules.FieldHeight - Rules.FloorThickness - Rules.CrateSize / 2 - row * Rules.CrateSize);

        Crate(240, 250);
        Ball(790, 200);
        Ball(850, 120);

        var pin = World.Spawn(Transform2D.At(Rules.Pin.X, Rules.Pin.Y), Sprite2D.Solid(Theme.Wall, Rules.PinSize, Rules.PinSize), new Collider2D());
        var bob = Ball(Rules.Hanging.X, Rules.Hanging.Y);
        physics.Sync();
        var rod = JointDef.Of(JointType.Distance, physics.BodyOf(pin.Id), physics.BodyOf(bob.Id), Rules.Pin);
        rod.AnchorB = Rules.Hanging;
        physics.Physics.CreateJoint(rod);

        FontId font;
        try
        {
            font = scene.Fonts.LoadSystemFont();
        }
        catch (IOException failed)
        {
            Console.Error.WriteLine($"no font ({failed.Message}); the count will not draw");
            font = default;
        }
        // The top left is where the stats view writes.
        World.Spawn(Transform2D.At(Rules.FieldWidth - 34, 30), new Text2D { Font = font, Size = 18, Color = Theme.Text, Alignment = TextAlignment.Right })
            .Name = Rules.CounterName;

        World.AddSystem(new ToggleViews(debug));
        World.AddSystem(new ThrowUp());
        World.AddSystem(new Drop(this, scene));
        World.AddSystem(new Count(physics));
        World.AddSystem(new Laser(physics, debug));
    }

    protected override void ProcessInput()
    {
        if (Application.Input.Keyboard.JustPressed(Key.Escape)) Application.RequestQuit();
        if (Application.Input.Keyboard.JustPressed(Key.F11) && Application.Window is { } window)
            window.Fullscreen = new Fullscreen { Kind = window.Fullscreen.Kind == FullscreenKind.Windowed ? FullscreenKind.Borderless : FullscreenKind.Windowed };
    }

    private void Wall(float x, float y, float width, float height, float rotation) =>
        World.Spawn(new Transform2D { X = x, Y = y, Rotation = rotation }, Sprite2D.Solid(Theme.Wall, width, height), new Collider2D());

    private Entity Crate(float x, float y) =>
        World.Spawn(Transform2D.At(x, y).Interpolated(), Sprite2D.Solid(Theme.Crate, Rules.CrateSize, Rules.CrateSize), new RigidBody2D(),
            new Collider2D { Friction = Rules.CrateFriction });

    private Entity Ball(float x, float y) =>
        World.Spawn(Transform2D.At(x, y).Interpolated(), new Sprite2D { Texture = _disc, Tint = Theme.Ball, Width = Rules.BallSize, Height = Rules.BallSize },
            new RigidBody2D(), new Collider2D { Shape = ColliderShape2D.Circle, Bounce = 0.5f });

    /// <summary>A white disc with a soft edge, for tinting.</summary>
    private static TextureId Disc(Textures2D textures)
    {
        const int Size = Rules.DiscSize, BytesPerPixel = 4;
        Span<byte> pixels = stackalloc byte[Size * Size * BytesPerPixel];
        for (var y = 0; y < Size; y++)
            for (var x = 0; x < Size; x++)
            {
                var dx = x + 0.5f - Size / 2f;
                var dy = y + 0.5f - Size / 2f;
                var cover = Math.Clamp(Size / 2f - MathF.Sqrt(dx * dx + dy * dy), 0, 1);
                var at = (y * Size + x) * BytesPerPixel;
                pixels[at] = pixels[at + 1] = pixels[at + 2] = 255;
                pixels[at + 3] = (byte)(cover * 255);
            }
        return textures.FromPixels(Size, Size, pixels, TextureFilter.Linear);
    }

    private static void ShowViews(DebugDrawing debug, bool on)
    {
        ref var views = ref debug.Views;
        views.Colliders = views.Bodies = views.Stats = on;
    }

    /// <summary>F3: the colliders, the bodies and the frame's numbers, as an editor's View menu would show them.</summary>
    [RunIn(Phase.Input)]
    internal sealed class ToggleViews(DebugDrawing debug) : GameSystem
    {
        protected override void Update()
        {
            if (Input.Keyboard.JustPressed(Key.F3)) ShowViews(debug, !debug.Views.Colliders);
        }
    }

    /// <summary>Space, or a controller's A: every moving body flung up, by writing its velocity.</summary>
    [RunIn(Phase.Fixed)]
    internal sealed class ThrowUp : GameSystem
    {
        protected override void Update()
        {
            if (!Input.Keyboard.JustPressed(Key.Space) && !Input.Gamepads.Any.JustPressed(GamepadButton.A)) return;
            foreach (var chunk in World.Entities.Query<RigidBody2D>())
                foreach (ref var body in chunk.Column<RigidBody2D>(0))
                    if (body.Kind == BodyKind2D.Dynamic) body.LinearVelocity.Y -= Rules.Throw;
        }
    }

    /// <summary>A crate where the left button went down, a ball where the right one did.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Drop(CratesGame game, Scene2D scene) : GameSystem
    {
        protected override void Update()
        {
            var mouse = Input.Mouse;
            if (mouse.JustPressed(MouseButton.Left)) game.Crate(scene.PointerInWorld.X, scene.PointerInWorld.Y);
            if (mouse.JustPressed(MouseButton.Right)) game.Ball(scene.PointerInWorld.X, scene.PointerInWorld.Y);
        }
    }

    /// <summary>What came into the basket and what left it, and the line over it.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Count(PhysicsWorld2D physics) : GameSystem
    {
        private const int LineRoom = 96;

        protected override void Update()
        {
            var basket = World.FindByName(Rules.BasketName);
            if (!basket.IsAlive) return;
            ref var held = ref basket.Get<Basket>().Value;
            foreach (var contact in physics.ContactsBegun)
                if (!contact.Other(basket.Id).IsNone) held.Inside++;
            foreach (var contact in physics.ContactsEnded)
                if (!contact.Other(basket.Id).IsNone && held.Inside > 0) held.Inside--;

            var counter = World.FindByName(Rules.CounterName);
            if (!counter.IsAlive) return;
            Span<char> line = stackalloc char[LineRoom];
            if (line.TryWrite($"{held.Inside} in the basket, {physics.BodyCount} bodies, {physics.AwakeCount} awake", out var written))
                counter.SetText(line[..written]);
        }
    }

    /// <summary>A ray across the floor, drawn as far as the first thing it meets.</summary>
    [RunIn(Phase.Update)]
    internal sealed class Laser(PhysicsWorld2D physics, DebugDrawing debug) : GameSystem
    {
        protected override void Update()
        {
            var from = new Vector2(Rules.LaserInset, Rules.LaserY);
            var to = new Vector2(Rules.FieldWidth - Rules.LaserInset, Rules.LaserY);
            var pen = debug.World2D.With(width: Rules.LaserWidth);
            if (physics.CastRay(from, to) is { } hit)
            {
                pen.Line2D(from, hit.Point, DebugColor.Red);
                debug.World2D.Cross2D(hit.Point, Rules.HitCross, DebugColor.Yellow);
            }
            else pen.Line2D(from, to, DebugColor.Red);
        }
    }
}
