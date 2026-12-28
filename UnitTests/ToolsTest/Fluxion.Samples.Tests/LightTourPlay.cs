// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer3D;
using LightTour;

namespace Fluxion.Samples.Tests;

/// <summary>The tour of light, gone through with the keys: each set is seen with what it is about and without it, and nothing of that is left once it is left.</summary>
[Plays("light", nameof(LightTour))]
internal static class LightTourPlay
{
    private const int Rooms = 15, OfAStorey = 5, FramesToArrive = 230, FramesToChange = 100, FramesToDusk = 360, MostFramesToNoon = 3000;
    private const float Noon = 12;
    /// <summary>After how many frames each a picture is taken while it goes from the noon on the roof back to the evening.</summary>
    private static readonly int[] FramesOfLeaving = [10, 11, 12, 13];

    /// <summary>From how much on a colour is taken to be another, of all that it can be: more than grain and what the frames before leave.</summary>
    private const float Seen = 0.03f;
    /// <summary>How much of the picture is another at the least with what a set is about and without it, and at the most of the whole house after all sets were gone to: its clouds, water, flames and carousel move by themselves.</summary>
    private const float LeastChanged = 0.01f, MostMoved = 0.08f;
    /// <summary>Where the sky ends in the picture of the whole house, as a share of its height: the clouds go on with the wind.</summary>
    private const float SkyEnds = 0.3f;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var world = game.State!.World;
        var camera = world.FindScript<TourCamera>()!;
        var stands = StandsOf(camera);
        Check.True(stands.Length == Rooms + 1 && stands.DistinctBy(stand => stand.Title).Count() == stands.Length, $"{stands.Length} sets, each called something else");
        Check.True(stands.All(stand => stand is { About.Length: > 0, Source.Length: > 0 } && Of(stand) is { SaidWith.Length: > 0, SaidWithout.Length: > 0 }), "each says what it is about, where that is, and what it is with it and without");
        game.Frames(FramesToArrive);
        game.Picture(pictures, "light");
        Check.True(Said() == camera.Overview && Compared() == "", "all of the house is seen to begin with: " + Said());
        var (overview, before) = (At(camera.Entity), Looks(game));
        var alike = new List<string>();

        // Along each storey and back along the next, so that every room is gone to once; then up to the roof.
        game.Press(Key.Right);
        for (var storey = 0; storey * OfAStorey < Rooms; storey++)
        {
            for (var step = 0; step < OfAStorey; step++)
            {
                CompareAt(stands[storey * OfAStorey + (storey % 2 == 0 ? step : OfAStorey - 1 - step)]);
                if (step < OfAStorey - 1) game.Press(storey % 2 == 0 ? Key.Right : Key.Left);
            }
            if ((storey + 1) * OfAStorey < Rooms) game.Press(Key.Up);
        }
        game.Press(Key.Left);
        game.Press(Key.Left);
        game.Press(Key.Up);
        CompareAt(stands[^1]);
        Check.True(stands.Count(stand => stand.IsSeen) == 1, "one of them knows that it is looked at");

        // The day goes by until noon, so that what it lit is seen to be dark again after.
        var day = stands[^1].Entity.GetScript<DayPasses>()!;
        for (var frame = 0; frame < MostFramesToNoon && MathF.Abs(day.Hour - Noon) > 0.5f; frame++) game.Frames(1);
        Check.True(MathF.Abs(day.Hour - Noon) <= 0.5f, $"a day goes by on the roof: it is {day.Hour:0.0} now");
        game.Picture(pictures, "light-noon");

        game.Press(Key.Space);
        foreach (var frames in FramesOfLeaving)
        {
            game.Frames(frames);
            game.Picture(pictures, $"light-left-{frames}");
        }
        game.Frames(FramesToDusk);
        game.Picture(pictures, "light-again");
        Check.True(Said() == camera.Overview && Compared() == "" && Vector3.Distance(At(camera.Entity), overview) < 0.01f, "all of the house is seen again");
        Check.True(Looks(game).Equals(before), "and the camera and the world are as they were");
        if (pictures is not null && Changed(pictures, "light", "light-again", SkyEnds) is var moved) Check.True(moved < MostMoved, $"and so is the house, but for {moved:P1} of it");
        game.Press(Key.E);
        Check.True(Looks(game).Equals(before) && stands.All(stand => Of(stand).IsWith), "where there is nothing to compare");
        Drags();
        Check.True(alike.Count == 0, "one sees what each is about" + (alike.Count == 0 ? "" : ", but not at " + string.Join(", ", alike)));

        // Pulled as far aside and up as can be, the camera still looks in through the open side of the room.
        void Drags()
        {
            const float halfOfARoom = 2.1f, itsFront = 1.6f;
            game.Press(Key.Space);
            game.Frames(FramesToArrive);
            var room = camera.Seen!.Entity.WorldPosition;
            foreach (var pull in (Vector2[])[new(-1200, 0), new(2400, 0), new(0, 1200)])
            {
                game.Point(new(640, 360));
                game.Button(KeyAction.Press);
                for (var part = 1; part <= 10; part++) game.Point(new Vector2(640, 360) + pull * part / 10);
                game.Button(KeyAction.Release);
                game.Frames(FramesToArrive);
                var away = At(camera.Entity) - room;
                Check.True(MathF.Abs(away.X) * itsFront / away.Z < halfOfARoom, $"pulled by {pull} it still looks in from the front, from {away}");
            }
            game.Picture(pictures, "light-pulled");
            game.Press(Key.Space);
            game.Frames(FramesToArrive);
        }

        void CompareAt(Stand stand)
        {
            var comparison = Of(stand);
            Check.True(stand.IsSeen && Said() == stand.Title && comparison.IsWith && Compared().EndsWith(comparison.SaidWith, StringComparison.Ordinal), $"at {stand.Title}: {Compared()}");
            Check.True(comparison.With.All(thing => thing.Enabled) && comparison.Without.All(thing => !thing.Enabled), "what it is about is there, and nothing in its place");
            var name = $"light-{Array.IndexOf(stands, stand) + 1:00}";
            game.Frames(FramesToArrive);
            game.Picture(pictures, name + "-with");
            var with = Looks(game);
            game.Press(Key.E);
            Check.True(!comparison.IsWith && Compared().EndsWith(comparison.SaidWithout, StringComparison.Ordinal), $"and without it: {Compared()}");
            Check.True(comparison.With.All(thing => !thing.Enabled) && comparison.Without.All(thing => thing.Enabled), "what it is about is gone, and what is in its place is there");
            Check.True(comparison.With.Length + comparison.Without.Length > 0 || !Looks(game).Equals(with) || stand.Entity.GetScript<DayPasses>() is not null, "something is another");
            game.Frames(FramesToChange);
            game.Picture(pictures, name + "-without");
            if (pictures is not null && Changed(pictures, name + "-with", name + "-without") is var changed)
            {
                Console.WriteLine($"{stand.Title}: {changed:P1} of the picture is another");
                if (changed < LeastChanged) alike.Add(stand.Title);
            }
            game.Press(Key.E);
            Check.True(comparison.IsWith && Compared().EndsWith(comparison.SaidWith, StringComparison.Ordinal), "and it is back");
        }

        string Said() => camera.Title.Entity.UiText();
        string Compared() => camera.Entity.GetScript<Compares>()!.Words.Entity.UiText();
    }

    /// <summary>What the camera and the world have that a set may lend them.</summary>
    private static (Exposure3D?, Lens3D?, DepthOfField3D?, MotionBlur3D?, Environment3D?, GlobalIllumination3D?) Looks(PlayedGame game)
    {
        var compares = game.State!.World.FindScript<Compares>()!;
        return (Has<Exposure3D>(compares.Entity), Has<Lens3D>(compares.Entity), Has<DepthOfField3D>(compares.Entity), Has<MotionBlur3D>(compares.Entity), Has<Environment3D>(compares.Surroundings), Has<GlobalIllumination3D>(compares.Surroundings));

        static T? Has<T>(Entity entity) where T : unmanaged => entity.TryGet<T>(out var part) ? part.Value : null;
    }

    /// <summary>How much of a picture is another in the other one, but for the words below: the share of all colours that differ so much that one sees it.</summary>
    private static float Changed(string folder, string name, string other, float begins = 0)
    {
        const float wordsBegin = 0.8f;
        var (here, there) = (PixelsOf(name), PixelsOf(other));
        var (changed, first, end) = (0, (int)(here.Length * begins), (int)(here.Length * wordsBegin));
        for (var at = first; at < end; at++)
            if (Math.Abs(here[at] - there[at]) > Seen * byte.MaxValue) changed++;
        return changed / (float)(end - first);

        byte[] PixelsOf(string called) => Fluxion.Image.Image.DecodeFile(Path.Combine(folder, called + ".png")).Pixels;
    }

    private static Comparison Of(Stand stand) => stand.Entity.GetScript<Comparison>() ?? throw new InvalidOperationException($"{stand.Title} has nothing to compare");

    private static Stand[] StandsOf(TourCamera camera)
    {
        var stands = new List<Stand>();
        foreach (var child in camera.Stands.Children)
            if (child.GetScript<Stand>() is { } stand) stands.Add(stand);
        return [.. stands];
    }

    private static Vector3 At(Entity entity) => entity.Get<Transform3D>().Value.Position;
}
