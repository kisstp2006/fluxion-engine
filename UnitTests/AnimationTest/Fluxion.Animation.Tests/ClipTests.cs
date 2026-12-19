// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Tracks, libraries and their files, thinning and blend spaces, with no world.</summary>
internal static class ClipTests
{
    public static void Run()
    {
        TracksGoBetweenTheirKeys();
        LibrariesReadBackAsWritten();
        PersonAndExpressionTracksReadBack();
        TracksThinToWhereTheyTurn();
        KeysAreFoundByHalving();
        TwoAxisSpacesWeighTheirPoints();
    }

    private static void TracksGoBetweenTheirKeys()
    {
        var track = new AnimationTrack("", "");
        track.Keys.AddRange([new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(10f)), new(2, TrackValue.Of(20f), Ease.QuadIn)]);
        Check(track.Sample(-1).Number == 0, "before the first key, its value");
        Check(track.Sample(0.5f).Number == 5, "half way along a straight line");
        Check(track.Sample(1.5f).Number == 12.5f, "half way along quad_in");
        Check(track.Sample(9).Number == 20, "past the last key, its value");
        track.Update = TrackUpdate.Discrete;
        Check(track.Sample(1.9f).Number == 10, "a discrete track holds the key before");
    }

    private const string OpenText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "open", "length": 0.5, "loop": "ping_pong", "tracks": [
            { "target": "Panel", "property": "Appearance.modulate", "update": "discrete",
              "keys": [ { "time": 0.5, "value": "#ff000080" }, { "time": 0, "value": [0, 1, 0, 1], "ease": "back_out" } ] },
            { "target": "", "property": "Transform2D.x,y", "keys": [ { "time": 0, "value": [1, 2] }, { "time": 0.2, "value": true }, { "time": 0.3 } ] } ] } ] }
        """;

    private static void LibrariesReadBackAsWritten()
    {
        var library = AnimationFile.Read(OpenText, "test.anim");
        var open = library.Find("open")!;
        Check(open.Loop == LoopMode.PingPong, "ping_pong read");
        Check(open.Tracks[0].Keys[0].Time == 0, "keys put in the order of their times");
        Check(open.Tracks[0].Keys[0].Ease == Ease.BackOut, "a key's curve read");
        Near(0.5f, open.Tracks[0].Keys[1].Value.Color.W, "a colour's alpha from hex", 0.01f);
        Check(open.Tracks[1].Keys.Count == 2, "a key with no value left out");
        var back = AnimationFile.Read(AnimationFile.Write(library), "back.anim");
        var again = back.Find("open")!;
        Check(again.Tracks[0].Update == TrackUpdate.Discrete, "discrete written back");
        Check(again.Length == 0.5f, "length written back");
        Check(again.Tracks[1].Keys[0].Value.Vector2.Y == 2, "a vector written back");
        var refused = false;
        try
        {
            AnimationFile.Read("{ \"fluxion_scene\": 3 }", "scene.anim");
        }
        catch (InvalidDataException)
        {
            refused = true;
        }
        Check(refused, "a file that is no library is refused");
    }

    private const string WaveText = """
        { "fluxion_animation": 1, "animations": [ { "name": "wave", "length": 1, "tracks": [
          { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] },
          { "target": "Avatar", "expression": "blinkLeft", "property": "weight", "keys": [ { "time": 0, "value": 1 } ] } ] } ] }
        """;

    private static void PersonAndExpressionTracksReadBack()
    {
        var library = AnimationFile.Read(WaveText, "wave.anim");
        var back = AnimationFile.Read(AnimationFile.Write(library), "back.anim");
        var wave = back.Find("wave")!;
        Check(wave.HumanoidTrackOf("", "leftUpperArm", "rotation") != null, "a person's track written back");
        Check(wave.ExpressionTrackOf("Avatar", "blinkLeft") != null, "an expression's track written back");
        Check(wave.TrackOf("", "rotation") == null && wave.TrackOf("Avatar", "weight") == null, "neither a track of a property");
        Check(wave.Copy().Tracks[1].Expression == "blinkLeft", "a copy keeps the expression");
    }

    private static void TracksThinToWhereTheyTurn()
    {
        var track = new AnimationTrack("A", "position");
        for (var at = 0; at <= 20; at++)
        {
            var time = at * 0.1f;
            track.Keys.Add(new(time, TrackValue.Of(new Vector3(0, time <= 1 ? time : 2 - time, 0))));
        }
        var before = track.Sample(0.55f).Vector3.Y;
        track.Thin(0.001f);
        Check(track.Keys.Count == 3, $"up and down thinned to three keys, not {track.Keys.Count}");
        Near(1, track.Keys[1].Time, "the turn kept");
        Near(before, track.Sample(0.55f).Vector3.Y, "the same way between", 0.002f);
        for (var at = 0; at < track.Keys.Count; at++) track.Keys[at] = track.Keys[at] with { Value = TrackValue.Of(new Vector3(2)) };
        track.Thin(0.001f);
        Check(track.Keys.Count == 1, "one that never moves is one key");
        track.Keys.Add(new(2, TrackValue.Of(new Vector3(2))));
        track.Update = TrackUpdate.Discrete;
        track.Thin(0.001f);
        Check(track.Keys.Count == 1, "a stepped one that never moves is one key");
        track.Keys.Add(new(2, TrackValue.Of(new Vector3(3, 2, 2))));
        track.Thin(0.001f);
        Check(track.Keys.Count == 2, "a stepped one that moves keeps its keys");
        var same = TrackValue.Of(Quaternion.Identity);
        Check(TrackValue.Apart(same, TrackValue.Of(new Quaternion(0, 0, 0, -1))) == 0, "a turn written the other way round is the same");
        Check(float.IsInfinity(TrackValue.Apart(same, TrackValue.Of(1f))), "values of two kinds are as far apart as can be");
    }

    private static void KeysAreFoundByHalving()
    {
        var track = new AnimationTrack("", "");
        for (var at = 0; at < 1000; at++) track.Keys.Add(new(at, TrackValue.Of(at * 2f)));
        Check(track.Sample(-5).Number == 0, "before them all");
        Check(track.Sample(5000).Number == 1998, "after them all");
        Near(1001, track.Sample(500.5f).Number, "between two");
        Near(14, track.Sample(7).Number, "on one");
        var cursor = 0;
        for (var time = 0f; time < 999; time += 0.37f) Near(time * 2, track.Sample(time, ref cursor).Number, "found from the last one, forwards", 2e-3f);
        for (var time = 998f; time > 0; time -= 3.1f) Near(time * 2, track.Sample(time, ref cursor).Number, "found from the last one, backwards", 2e-3f);
        track.Update = TrackUpdate.Discrete;
        Check(track.Sample(500.9f).Number == 1000, "a stepped one holds the key before");
    }

    private static void TwoAxisSpacesWeighTheirPoints()
    {
        var space = new BlendSpace("move") { Axes = 2 };
        foreach (var at in (ReadOnlySpan<Vector2>)[new(0, 0), new(0, 1), new(1, 0), new(-1, 0)]) space.Points.Add(new BlendPoint("a", at));
        Span<float> weights = stackalloc float[4];
        for (var point = 0; point < space.Points.Count; point++)
        {
            space.WeightsAt(space.Points[point].At, weights);
            for (var other = 0; other < weights.Length; other++) Near(other == point ? 1 : 0, weights[other], $"point {point} alone at its place", 1e-5f);
        }
        space.WeightsAt(new Vector2(0.25f, 0.25f), weights);
        Near(1, weights[0] + weights[1] + weights[2] + weights[3], "between them, weights add to one", 1e-5f);
        Check(weights[0] > weights[1] && weights[1] > 0 && weights[2] > 0, "the nearest most, the others some");
        Check(weights[3] == 0, "one on the far side none");
    }
}
