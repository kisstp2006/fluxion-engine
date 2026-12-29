// SPDX-License-Identifier: MIT OR Apache-2.0
// The calls graphs are made of, as C# has them.
using System.Numerics;
using Fluxion.Animation.Tweens;
using Fluxion.Core.Assets;
using Fluxion.Core.Input;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Renderer2D;

namespace Fluxion.GraphGames.Tests;

internal static class CallTests
{
    private const float Near = 1e-3f;

    public static void Run(Action<bool, string> check)
    {
        using var game = new Game("calls", "Animation");
        Places2D(game, check);
        Places3D(game, check);
        Slides(game, check);
        Groups(game, check);
        Sounds(game, check);
        Actions(game, check);
        Saves(game, check);
        Ends(game, check);
    }

    private static bool Is(Vector2 one, float x, float y) => Vector2.Distance(one, new Vector2(x, y)) < Near;
    private static bool Is(Vector3 one, float x, float y, float z) => Vector3.Distance(one, new Vector3(x, y, z)) < Near;

    private static void Places2D(Game game, Action<bool, string> check)
    {
        // Hung from one that is turned a quarter, twice as large, and stands elsewhere.
        var ship = game.World.Spawn(new Transform2D { X = 100, Y = 50, Rotation = MathF.PI / 2, ScaleX = 2, ScaleY = 2 });
        var gun = game.World.Spawn(Transform2D.At(10, 0));
        gun.SetParent(ship);
        check(Is(gun.PlaceIn2D(), 100, 70), $"a thing's place is in the world: {gun.PlaceIn2D()}");
        gun.PutAt(new Vector2(100, 90));
        check(Is(gun.PlaceIn2D(), 100, 90) && Is(gun.Get<Transform2D>().Value.Position, 20, 0), $"it is put where it is told, whatever it hangs from: {gun.PlaceIn2D()}");
        gun.Move(new Vector2(5, 0));
        check(Is(gun.PlaceIn2D(), 100, 100), $"it moves along the axes of what it hangs from: {gun.PlaceIn2D()}");
        check(!gun.MoveTowards(new Vector2(130, 100), 10) && Is(gun.PlaceIn2D(), 110, 100), $"towards a place it goes as far as it may: {gun.PlaceIn2D()}");
        check(gun.MoveTowards(new Vector2(130, 100), 25) && Is(gun.PlaceIn2D(), 130, 100), $"and stops there: {gun.PlaceIn2D()}");
        check(gun.MoveTowards(new Vector2(130, 100), 0), "where it is it is there");
        gun.SetAngle(30);
        gun.Turn(15);
        check(MathF.Abs(gun.AngleIn2D() - 45) < Near, $"it turns by degrees: {gun.AngleIn2D()}");
        gun.Face(new Vector2(130, 200));
        check(MathF.Abs(gun.AngleIn2D()) < Near, $"it looks down where the ship is turned that way already: {gun.AngleIn2D()}");
        check(MathF.Abs(gun.DistanceIn2D(ship) - MathF.Sqrt(30 * 30 + 50 * 50)) < Near, $"and is so far from the ship: {gun.DistanceIn2D(ship)}");
    }

    private static void Places3D(Game game, Action<bool, string> check)
    {
        var cart = game.World.Spawn(Transform3D.At(10, 0, 0));
        cart.TurnLeft(90);
        var lamp = game.World.Spawn(Transform3D.At(0, 2, -1));
        lamp.SetParent(cart);
        check(Is(lamp.PlaceIn3D(), 9, 2, 0), $"a thing's place is in the world, before a cart turned to its left: {lamp.PlaceIn3D()}");
        cart.MoveForward(3);
        check(Is(cart.PlaceIn3D(), 7, 0, 0) && Is(cart.FacingIn3D(), -1, 0, 0), $"the cart goes the way it faces: {cart.PlaceIn3D()}, {cart.FacingIn3D()}");
        lamp.PutAt(new Vector3(7, 5, 0));
        check(Is(lamp.Get<Transform3D>().Value.Position, 0, 5, 0), "it is put where it is told, whatever it hangs from");
        check(!lamp.MoveTowards(new Vector3(7, 5, 4), 1) && Is(lamp.PlaceIn3D(), 7, 5, 1) && lamp.MoveTowards(new Vector3(7, 5, 4), 3), "towards a place it goes as far as it may, and stops there");
        lamp.SetAngles(new Vector3(0, 30, 0));
        lamp.TurnAbout(Vector3.UnitY, 15);
        check(MathF.Abs(lamp.AnglesIn3D().Y - 45) < 0.01f, $"it turns by degrees: {lamp.AnglesIn3D()}");
        lamp.TurnAbout(Vector3.Zero, 15);
        lamp.Face(lamp.PlaceIn3D() + Vector3.UnitZ);
        check(Is(lamp.FacingIn3D(), 0, 0, 1), $"it looks at a place: {lamp.FacingIn3D()}");
        check(MathF.Abs(lamp.DistanceIn3D(cart) - MathF.Sqrt(25 + 16)) < Near, $"and is so far from the cart: {lamp.DistanceIn3D(cart)}");
    }

    private static void Slides(Game game, Action<bool, string> check)
    {
        var lift = game.World.Spawn(Transform2D.At(0, 0));
        var up = lift.SlideTo(new Vector2(0, -60), 1);
        game.Seconds(0.5f);
        check(!up.IsCompleted && MathF.Abs(lift.PlaceIn2D().Y + 30) < 3, $"half the time takes it half the way: {lift.PlaceIn2D()}");
        // Told to come down before it is up: who waited for the first goes on, and only the second moves it.
        var down = lift.SlideTo(Vector2.Zero, 0.5f);
        game.Frames(1);
        check(up.IsCompletedSuccessfully && !down.IsCompleted, "taken elsewhere, whoever waited for it goes on");
        game.Seconds(0.6f);
        check(down.IsCompletedSuccessfully && Is(lift.PlaceIn2D(), 0, 0), $"it comes down: {lift.PlaceIn2D()}");
        var (turns, slides) = (lift.TurnTo(180, 0.2f), lift.SlideTo(new Vector2(10, 0), 0.4f));
        game.Seconds(0.25f);
        check(turns.IsCompletedSuccessfully && !slides.IsCompleted && MathF.Abs(lift.AngleIn2D() - 180) < Near, "it turns and slides at a time, each its own while");
        lift.Despawn();
        game.Frames(2);
        check(slides.IsCompleted, "a thing that goes has nobody wait for good");
        var door = game.World.Spawn(Transform3D.At(1, 0, 0));
        var (opens, rises) = (door.TurnTo(new Vector3(0, 90, 0), 0.1f), door.SlideTo(new Vector3(1, 2, 0), 0.1f));
        game.Seconds(0.2f);
        var placeless = Assert.Throws(() => game.World.Spawn().SlideTo(Vector3.One, 1));
        check(placeless.Contains(nameof(Transform3D)), $"one that has no place says so: {placeless}");
        check(opens.IsCompletedSuccessfully && rises.IsCompletedSuccessfully && MathF.Abs(door.AnglesIn3D().Y - 90) < 0.01f && Is(door.PlaceIn3D(), 1, 2, 0), "so in 3D");
    }

    private static void Groups(Game game, Action<bool, string> check)
    {
        var (first, second) = (game.World.Spawn(), game.World.Spawn());
        first.AddToGroup("guards");
        second.AddToGroup("guards");
        check(first.IsInGroup("guards") && !first.IsInGroup("cooks"), "a thing is in the group it is put in");
        first.TakeFromGroup("guards");
        check(!first.IsInGroup("guards") && second.IsInGroup("guards"), "and in it no more once taken out");
    }

    private static void Sounds(Game game, Action<bool, string> check)
    {
        var bell = game.Sound("bell.wav", 0.3f);
        var tower = game.World.Spawn(Transform3D.At(5, 0, 0));
        tower.PlaySound(bell, volume: 0.5f, pitch: 2);
        Entity sound = default;
        foreach (var child in tower.Children) sound = child;
        ref readonly var played = ref sound.Get<AudioPlayer>().Value;
        check(sound.Has<AudioSpatial3D>() && Is(sound.PlaceIn3D(), 5, 0, 0) && MathF.Abs(played.VolumeDb + 6.02f) < 0.01f && played.Pitch == 2,
              $"a sound from a thing is where the thing is, half as loud: {played.VolumeDb} dB");
        game.Seconds(0.1f);
        check(game.Playing == 1, "it plays");
        game.Seconds(0.3f);
        check(game.Playing == 0 && !sound.IsAlive, "and goes at its end");

        // The game has no more voices than this.
        var before = game.Playing;
        for (var sounds = 0; sounds < 200; sounds++) tower.PlaySound(bell);
        game.Seconds(0.1f);
        check(game.Playing < 200, $"those that nothing can play go at once: {game.Playing} are left");
        game.Seconds(0.5f);
        check(game.Playing == before, $"and none stays: {game.Playing}");

        var radio = game.World.Spawn(new AudioPlayer());
        radio.SetSound(bell);
        check(!radio.Get<AudioPlayer>().Value.Clip.IsNone, "a thing's own sound is given a file");
        var wrong = Assert.Throws(() => tower.SetSound(bell));
        check(wrong.Contains("AudioPlayer"), $"one that has none says so: {wrong}");
    }

    private static void Actions(Game game, Action<bool, string> check)
    {
        var actions = game.Application.Input.Actions;
        var (down, up) = (actions.Add(new InputActionDefinition("down", [])), actions.Add(new InputActionDefinition("up", [])));
        down.Press(0.5f);
        game.Frames(1);
        check(actions.IsDown("down") && actions.Strength("down") == 0.5f && actions.Axis("up", "down") == 0.5f && !actions.IsDown("up"), "actions are asked by their names");
        check(actions.Vector("up", "up", "up", "down").Y == 0.5f, "four of them give a direction");
        var wrong = Assert.Throws(() => actions.IsDown("donw"));
        check(wrong.Contains("donw"), $"one that is not there says so: {wrong}");
        var before = GC.GetAllocatedBytesForCurrentThread();
        var held = 0;
        for (var asked = 0; asked < 1000; asked++) held += actions.IsDown("down") ? 1 : 0;
        check(held == 1000 && GC.GetAllocatedBytesForCurrentThread() == before, "asking by a name leaves no garbage");
        down.Release();
        game.Frames(1);
        check(!actions.IsDown("down"), "and let go");
    }

    private static void Saves(Game game, Action<bool, string> check)
    {
        var saved = game.Application.Saved;
        check(saved.Number("best", 7) == 7 && saved.Text("name") == "" && !saved.IsYes("won"), "nothing is saved at first");
        saved.SetNumber("best", 12.5f);
        saved.SetText("name", "Ágnes \"A\"");
        saved.SetYes("won", true);
        saved.SetNumber("gone", 1);
        saved.Forget("gone");
        check(saved.Number("best") == 12.5f && saved.Text("name") == "Ágnes \"A\"" && saved.IsYes("won") && saved.Number("gone") == 0, "what is saved is there by its name");
        check(saved.Text("best") == "" && saved.Number("name", 3) == 3, "of its own kind");
        var file = Path.Combine(game.Folder, "user", "values", "saved.json");
        game.Frames(1);
        check(!File.Exists(file), "it is not written each frame");
        Thread.Sleep(1050);
        game.Frames(1);
        check(File.Exists(file), "but a moment later");
        saved.SetNumber("best", 20);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var score = 0; score < 1000; score++) saved.SetNumber("best", score + saved.Number("best") * 0);
        saved.SetText("name", "Ágnes \"A\"");
        check(GC.GetAllocatedBytesForCurrentThread() == before, "changing a value leaves no garbage");

        // Another run reads the file as it is.
        using (var second = game.Open()) check(second.Saved.Number("best") == 12.5f && second.Saved.Text("name") == "Ágnes \"A\"" && second.Saved.IsYes("won"), "another run finds what was written");
    }

    private static void Ends(Game game, Action<bool, string> check)
    {
        game.State.Quit();
        check(!game.Application.RunFrame() || game.Application.QuitRequested, "the game ends when it is told to");
    }
}

internal static class Assert
{
    /// <summary>What a call that must fail says.</summary>
    public static string Throws(Action call)
    {
        try
        {
            call();
        }
        catch (Exception wrong)
        {
            return wrong.Message;
        }
        return "";
    }
}
