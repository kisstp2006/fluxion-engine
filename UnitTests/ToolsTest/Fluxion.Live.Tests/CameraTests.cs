// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Play;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>A running game's picture seen by a camera that is steered by hand, and clicked in.</summary>
internal static class CameraTests
{
    private const int Width = 800, Height = 600;
    private const uint Accent = 0x20C0FF;
    private static readonly Vector2 Middle = new(Width / 2f, Height / 2f);
    private static readonly LiveSteering Keys = new(
    [
        new("fly-forward", "W"), new("fly-back", "S"), new("fly-left", "A"), new("fly-right", "D"), new("fly-up", "E"), new("fly-down", "Q"), new("fly", "RightDrag"), new("slide", "MiddleDrag"),
        new("turn-about", "LeftDrag", (int)Mods.Alt), new("nearer", "Wheel"), new("pick-part", "LeftClick", (int)Mods.Alt), new("free", "F8"), new("fly-faster-than-that", "Nokey"),
    ], Accent, "free");

    /// <summary>Stands in for what draws a world: a camera, and what it sees, which is all over the picture.</summary>
    private sealed class Drawn : IPictureThings
    {
        public Transform3D Camera = Transform3D.At(0, 2, 10);
        public Sight3D Sight = new(1);
        public ToolView2D Shown = new(new(400, 300));
        public List<SeenThing> Seen = [];
        public Task IsReady = Task.CompletedTask;

        public Drawn(GameWorld world, bool isFlat = false)
        {
            if (isFlat) (Flat(world).Shown, Flat(world).Things) = (() => Shown, this);
            else
            {
                var view = Space(world);
                view.Source = (out Transform3D placed) =>
                {
                    placed = Camera;
                    return true;
                };
                (view.Sight, view.Things) = (() => Sight, this);
            }
        }

        public Task Ready(Vector2 pointer) => IsReady;
        public void At(Vector2 pointer, List<SeenThing> seen) => seen.AddRange(Seen);
        public void EdgesOf(Entity thing, List<(Vector2 From, Vector2 To)> edges) => edges.Add((new(100, 50.5f), new(300, 50.5f)));
    }

    /// <summary>A game whose world is drawn flat from its beginning.</summary>
    private sealed class Flatland : GameState
    {
        public Drawn Drawn { get; private set; } = null!;
        protected override void OnActivated() => Drawn = new(World, isFlat: true);
    }

    private static Viewpoint3D Space(GameWorld world) => world.ModuleOrAdd<Viewpoint3D>();
    private static Viewpoint2D Flat(GameWorld world) => world.ModuleOrAdd<Viewpoint2D>();

    private static Watched Joined() => new("--capture", Path.Combine(Path.GetTempPath(), "fluxion-live-camera.png"), "--frames", "0", "--width", $"{Width}", "--height", $"{Height}");

    // ---- What a hand does

    private static void Button(this Watched game, MouseButton button, KeyAction action, Vector2 at, Mods held = Mods.None) =>
        game.Application.Send(new Event { Kind = EventKind.MouseButton, Button = new() { Button = button, Action = action, X = at.X, Y = at.Y, Mods = held } });

    private static void Move(this Watched game, Vector2 to) => game.Application.Send(new Event { Kind = EventKind.Cursor, Cursor = new() { X = to.X, Y = to.Y } });
    private static void Wheel(this Watched game, float notches) => game.Application.Send(new Event { Kind = EventKind.Scroll, Scroll = new() { Y = notches } });

    private static void Key(this Watched game, Key key, KeyAction action = KeyAction.Press, Mods held = Mods.None) =>
        game.Application.Send(new Event { Kind = EventKind.Key, Key = new() { Key = key, VirtualKey = key, Action = action, Mods = held } });

    private static void Drag(this Watched game, MouseButton button, Vector2 by, Mods held = Mods.None)
    {
        game.Button(button, KeyAction.Press, Middle, held);
        game.Move(Middle + by);
        game.Button(button, KeyAction.Release, Middle + by, held);
        game.Application.RunFrame();
    }

    private static void Click(this Watched game, Vector2 at, Mods held = Mods.None)
    {
        game.Button(MouseButton.Left, KeyAction.Press, at, held);
        game.Button(MouseButton.Left, KeyAction.Release, at, held);
    }

    private static bool Near(Vector3 one, Vector3 other, float by = 1e-3f) => Vector3.Distance(one, other) < by;

    private static LiveEye? Eye(this Watched game)
    {
        var eye = game.Live.EyeAsync();
        game.Until(() => eye.IsCompleted, "it says from where it is seen");
        return eye.Result;
    }

    // ---- The tests

    public static void InSpace()
    {
        using var game = Joined();
        var (live, clicks) = (game.Live, new Heard<LiveClick>());
        live.Clicked += clicks.Add;
        Check(live.Can("camera") && live.State.Camera == LiveCamera.None, "a world that nothing draws is not flown about in");
        live.FlyFreely(true);
        game.Rest(0.1);
        Check(!game.Application.IsInputLent && live.State.Camera == LiveCamera.None && game.Eye() is null, "also not when it is asked for");

        var (drawn, view) = (new Drawn(game.World), Space(game.World));
        var thing = game.World.Named("Tree");
        drawn.Seen.Add(new(thing, 5));
        game.Until(() => live.State is { Camera: LiveCamera.Own, IsFlat: false }, "one that is drawn has its own camera");
        Check(game.Eye() is { IsFlat: false, Distance: 5 } own && Near(own.Place, drawn.Camera.Position) && MathF.Abs(own.Height - 10 * MathF.Tan(0.5f)) < 1e-3f, "it is known from where it is seen, and what stands in its middle");

        live.Steer(Keys);
        game.Application.Input.Mouse.Locked = true;
        live.FlyFreely(true);
        game.Until(() => live.State.Camera == LiveCamera.Free, "it is seen by a free one");
        Check(view.Tool is { FieldOfView: 1 } begun && Near(begun.Placed.Position, drawn.Camera.Position) && begun.Placed.Rotation == drawn.Camera.Rotation, "which begins where its own stands");
        drawn.Camera = Transform3D.At(50, 50, 50);
        game.Rest(0.05);
        Check(Near(view.Tool!.Value.Placed.Position, new(0, 2, 10)), "and does not go with that");

        game.Drag(MouseButton.Right, new(100, 0));
        var turned = view.Tool!.Value.Placed;
        Check(Near(turned.Position, new(0, 2, 10)) && turned.Forward.X > 0.3f, $"the right button looks about: {turned.Forward}");
        Check(clicks.Count == 0, "which is no click");
        var pivot = turned.Position + turned.Forward * 5;
        game.Drag(MouseButton.Left, new(0, 80), Mods.Alt);
        var about = view.Tool!.Value.Placed;
        Check(!Near(about.Position, turned.Position, 0.5f) && Near(about.Position + about.Forward * 5, pivot), "Alt and the left one go round what stood in the middle");
        game.Drag(MouseButton.Middle, new(30, 0));
        var slid = view.Tool!.Value.Placed;
        Check(slid.Rotation == about.Rotation && Vector3.Dot(slid.Position - about.Position, about.Right) < -0.1f, "the middle one slides");
        game.Move(Middle);
        game.Wheel(2);
        game.Application.RunFrame();
        Check(Near(view.Tool!.Value.Placed.Position, slid.Position + slid.Forward * (5 - 5 * 0.85f * 0.85f)), "the wheel goes nearer");

        // Flying takes a held button and the time that it is held.
        var from = view.Tool!.Value.Placed;
        float Gone() => Vector3.Dot(view.Tool!.Value.Placed.Position - from.Position, from.Forward);
        game.Key(Platform.Key.W);
        game.Rest(0.1);
        Check(Gone() == 0 && !game.Application.Input.Keyboard.IsDown(Platform.Key.W), "a key alone does nothing, also not in the game");
        game.Button(MouseButton.Right, KeyAction.Press, Middle);
        game.Key(Platform.Key.W);
        game.Rest(0.3);
        var slow = Gone();
        Check(slow is > 0.7f and < 3, $"with the right button held it flies: {slow} m in 0.3 s");
        game.Key(Platform.Key.LeftShift, held: Mods.Shift);
        game.Rest(0.3);
        Check(Gone() - slow > 2 * slow, $"and with Shift three times as fast: {Gone() - slow} m");
        game.Key(Platform.Key.LeftShift, KeyAction.Release);
        game.Wheel(-60);
        game.Rest(0.05);
        var before = Gone();
        game.Rest(0.2);
        Check(Gone() - before < 0.05f, $"the wheel makes it slower then: {Gone() - before} m");
        game.Key(Platform.Key.W, KeyAction.Release);
        game.Button(MouseButton.Right, KeyAction.Release, Middle);
        game.Rest(0.05);
        before = Gone();
        game.Rest(0.1);
        Check(Gone() == before && clicks.Count == 0, "let go of, it stands");
        Check(game.Eye() is { IsFlat: false } seen && Near(seen.Place, view.Tool!.Value.Placed.Position), "and it is known where");

        // What is picked, and the lines round it.
        game.Click(new(20, 30));
        game.Until(() => clicks.Last is { Things: [var clicked], Adds: false, IsPart: false, IsAgain: false } && clicked == thing.Id.Value, "what is clicked on is told");
        game.Click(new(21, 30), Mods.Control);
        game.Until(() => clicks.Last is { Adds: true, IsAgain: true }, "and that it is picked beside others, at the same place");
        game.Click(new(200, 30), Mods.Alt);
        game.Until(() => clicks.Last is { IsPart: true, IsAgain: false }, "or that it is the very thing");
        var later = new TaskCompletionSource();
        (drawn.IsReady, var count) = (later.Task, clicks.Count);
        game.Click(new(20, 30));
        game.Rest(0.1);
        Check(clicks.Count == count, "what is not known yet is not told");
        later.SetResult();
        game.Until(() => clicks.Count == count + 1, "until it is");
        Check(PixelAt(game, 200, 50) == 0, "nothing is drawn round what is not picked");
        live.Pick([thing.Id.Value]);
        game.Until(() => PixelAt(game, 200, 50) == Accent, "round what is, lines are, in the colour that was asked for");

        // Its own key gives the game its own back.
        game.Key(Platform.Key.F8);
        game.Until(() => live.State.Camera == LiveCamera.Own, "the key for it ends it from within the game");
        Check(view.Tool is null && !game.Application.IsInputLent, "all is as it was");
        game.Until(() => PixelAt(game, 200, 50) == 0, "and nothing is in the way of who plays");
        game.Key(Platform.Key.W);
        game.Click(new(20, 30));
        game.Rest(0.1);
        Check(clicks.Count == count + 1 && game.Application.Input.Keyboard.IsDown(Platform.Key.W), "and the mouse and the keys are the game's");

        // Held still, it is clicked in without that.
        game.Application.IsHeld = true;
        game.Until(() => PixelAt(game, 200, 50) == Accent, "held still, what is picked is framed too");
        game.Click(new(20, 30));
        game.Until(() => clicks.Count == count + 2, "and it is clicked in");
        game.Button(MouseButton.Right, KeyAction.Press, Middle);
        game.Move(Middle + new Vector2(50, 0));
        game.Button(MouseButton.Right, KeyAction.Release, Middle);
        game.Rest(0.05);
        Check(view.Tool is null, "but not flown about in");
        live.FlyFreely(true);
        game.Until(() => live.State.Camera == LiveCamera.Free, "that it is as well when it is asked for");
        game.Drag(MouseButton.Right, new(100, 0));
        Check(view.Tool!.Value.Placed.Forward.X > 0.3f, "while it stands still");
        game.Leave();
        game.Until(() => view.Tool is null && !game.Application.IsInputLent && !game.Application.IsHeld, "an editor that goes leaves the game its own camera");
    }

    private static uint PixelAt(Watched game, int x, int y)
    {
        const int Bytes = 4;
        var at = (y * Width + x) * Bytes;
        var pixels = game.Application.Graphics!.ReadPixels();
        return (uint)(pixels[at] << 16 | pixels[at + 1] << 8 | pixels[at + 2]);
    }

    public static void Elsewhere()
    {
        using var game = Joined();
        var live = game.Live;
        live.Steer(Keys);

        // Without depth: as much of the world is seen from where one with depth sees so much.
        var drawn = new Drawn(game.World) { Sight = new(0, Height: 12) };
        drawn.Seen.Add(new(game.World.Named("Tree"), 5));
        game.Until(() => live.State.Camera == LiveCamera.Own, "drawn");
        live.FlyFreely(true);
        game.Until(() => live.State.Camera == LiveCamera.Free, "free of a camera without depth");
        var eye = game.Eye()!;
        Check(MathF.Abs(eye.Height - 12) < 1e-3f && Near(eye.Place + Vector3.Transform(-Vector3.UnitZ, eye.Turn) * eye.Distance, new(0, 2, 5)), $"as much is seen of it, and the same is in the middle: {eye}");

        // Another world, flat, in which it begins anew.
        var land = new Flatland();
        game.Application.SetState(land);
        game.Until(() => game.Application.State == land && Flat(game.World).Tool is not null, "another world is flown about in as well");
        var flat = land.Drawn;
        Check(live.State is { Camera: LiveCamera.Free, IsFlat: true } && Flat(game.World).Tool == flat.Shown, "from where its own camera stands");
        flat.Shown = new(new(9999, 0));
        game.Drag(MouseButton.Right, new(40, -20));
        Same(Flat(game.World).Tool!.Value.Middle, new(360, 320), "a flat one is slid by the button that flies elsewhere");
        game.Move(new(0, 0));
        game.Wheel(100);
        game.Application.RunFrame();
        Check(Flat(game.World).Tool is { Zoom: FreeView2D.MostZoom } near && Vector2.Distance(near.Middle, new(-40 + 400 / 64f, 20 + 300 / 64f)) < 0.05f, $"and the wheel shows it larger about the pointer: {Flat(game.World).Tool}");
        Check(game.Eye() is { IsFlat: true, Height: Height / 64f }, "which is known");

        // One whose scene comes later.
        land = new();
        game.Application.SetState(land);
        game.Until(() => game.Application.State == land && Flat(game.World).Tool is not null, "one that has no camera yet is flat");
        _ = new Drawn(game.World);
        game.Until(() => Space(game.World).Tool is { } there && Near(there.Placed.Position, new(0, 2, 10)), "and seen in space once it has one");
        Check(Flat(game.World).Tool is null, "what is drawn flat over it goes on following the game");

        // What was picked last is steered: here something flat over a world in space.
        var clicks = new Heard<LiveClick>();
        live.Clicked += clicks.Add;
        land.Drawn.Seen.Add(new(game.World.Named("Heart"), 0));
        game.Click(new(10, 10));
        game.Until(() => clicks.Last is { Things: [_] }, "what is flat is picked");
        var stands = Space(game.World).Tool;
        game.Drag(MouseButton.Middle, new(40, 0));
        Check(Flat(game.World).Tool is { Middle.X: 360 } && Space(game.World).Tool == stands, "and slid");
        live.FlyFreely(false);
        game.Until(() => live.State.Camera == LiveCamera.Own && Flat(game.World).Tool is null && Space(game.World).Tool is null, "all is the game's again");
    }
}
