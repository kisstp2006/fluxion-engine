// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Input;
using Fluxion.Platform;
using Fluxion.Renderer2D;

namespace Fluxion.Samples.Tests;

/// <summary>The balloon that graphs alone have fly: every star collected, begun again, and ended.</summary>
[Plays("2d-graphs", "BalloonInGraphs")]
internal static class BalloonInGraphsPlay
{
    private const int Stars = 5;
    private const float Speed = 235, RightEdge = 916, Near = 6;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        Entity Thing(string name) => game.State!.World.FindByName(name);
        Vector2 PlaceOf(string name) => Thing(name).Get<Transform2D>().Value.Position;
        bool Waits(string star) => Thing(star).Groups.Contains("star");
        int Left() => Enumerable.Range(1, Stars).Count(star => Waits($"Star {star}"));
        var (start, hint) = (PlaceOf("Balloon"), Thing("Hint").Text().ToString());
        Check.True(Left() == Stars, "every star waits to be collected");
        game.Picture(pictures, "balloon 0");

        // The least of a few rounds: a list that has to grow once is not a frame's.
        const int Rounds = 3;
        var least = long.MaxValue;
        for (var round = 0; round < Rounds; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            game.Frames(60);
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Check.True(least == 0 || pictures is not null, $"while nobody plays, a frame takes no memory: {least} bytes in 60");

        const int Frames = 30;
        game.Hold(Frames, Key.D);
        var way = PlaceOf("Balloon").X - start.X;
        Check.True(MathF.Abs(way - Speed * Frames / 60) < Speed / 30, $"the balloon goes as fast as its graph's value says: {way} px in half a second");
        game.Hold(240, Key.D);
        Check.True(PlaceOf("Balloon").X == RightEdge, $"and no farther than the picture's edge: {PlaceOf("Balloon").X}");

        for (var star = 1; star <= Stars; star++)
        {
            var name = $"Star {star}";
            // Some are met on the way to others.
            if (Waits(name)) FlyTo(game, () => PlaceOf("Balloon"), PlaceOf(name));
            game.Until(() => !Waits(name), $"{name} is collected as the balloon comes near");
            game.Until(() => Vector2.Distance(PlaceOf(name), PlaceOf($"Slot {star}")) < 1, "and slides to its slot", mostFrames: 60);
            if (star == 2) game.Picture(pictures, "balloon 2");
        }
        Check.True(Left() == 0, "none is left");
        game.Frames(2);
        var won = Thing("Hint").Text().ToString();
        Check.True(won != hint && won.StartsWith("All stars collected"), $"with the last one the game says so: {won}");
        game.Picture(pictures, "balloon 5");

        game.Press(Key.R);
        game.Until(() => Left() == Stars && PlaceOf("Balloon") == start && Thing("Hint").Text().ToString() == hint, "R begins again");
        game.Press(Key.Escape);
        Check.True(game.QuitRequested, "and Esc ends the game");
    }

    /// <summary>Holds the keys that lead there, as a player does, until it is near.</summary>
    private static void FlyTo(PlayedGame game, Func<Vector2> balloon, Vector2 place)
    {
        (Key Key, Func<Vector2, bool> Leads)[] keys =
            [(Key.A, static way => way.X < -Near), (Key.D, static way => way.X > Near), (Key.W, static way => way.Y < -Near), (Key.S, static way => way.Y > Near)];
        var held = new HashSet<Key>();
        for (var frame = 0; frame < 600 && place - balloon() is var way && way.Length() > 2 * Near; frame++)
        {
            foreach (var (key, leads) in keys)
                if (leads(way) && held.Add(key)) game.Down(key);
                else if (!leads(way) && held.Remove(key)) game.Up(key);
            game.Frames(1);
        }
        foreach (var key in held) game.Up(key);
        game.Frames(1);
    }
}
