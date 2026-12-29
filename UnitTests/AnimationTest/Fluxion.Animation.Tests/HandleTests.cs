// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Animation.Clips;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Keys whose curve is drawn by free handles, and that every other key is what it was.</summary>
internal static class HandleTests
{
    public static void Run()
    {
        KeysWithNoneAreSampledAsBefore();
        ACurveGoesByItsHandles();
        AMissingOneIsAThirdOfTheStraightWay();
        TimesAreHeldBetweenTheKeys();
        AllThatHasAWayBends();
        HandlesStayWithTheirKeys();
        FilesHoldThem();
        AWrongOneIsPassedOver();
        SamplingLeavesNoGarbage();
    }

    private static AnimationTrack TrackOf(params ReadOnlySpan<AnimationKey> keys)
    {
        var track = new AnimationTrack("", "");
        track.Keys.AddRange(keys);
        return track;
    }

    private static bool IsSameToTheBit(TrackValue one, TrackValue other) => one.Kind == other.Kind && MemoryMarshal.AsBytes([one.Data]).SequenceEqual(MemoryMarshal.AsBytes([other.Data]));

    /// <summary>What a segment with no handles gave before there were any.</summary>
    private static TrackValue Plain(in AnimationKey before, in AnimationKey key, float time) =>
        TrackValue.Lerp(before.Value, key.Value, Easing.Apply(key.Ease, (time - before.Time) / (key.Time - before.Time)));

    private static void KeysWithNoneAreSampledAsBefore()
    {
        Check(Unsafe.SizeOf<AnimationKey>() == 28, $"a key is no larger: {Unsafe.SizeOf<AnimationKey>()}");
        var chance = new Random(12);
        float Any() => chance.NextSingle() * 20 - 10;
        Func<TrackValue>[] kinds =
        [
            () => TrackValue.Of(Any()), () => TrackValue.Of(new Vector2(Any(), Any())), () => TrackValue.Of(new Vector3(Any(), Any(), Any())), () => TrackValue.Of(new Vector4(Any(), Any(), Any(), Any())),
            () => TrackValue.OfColor(new Vector4(Any(), Any(), Any(), Any())), () => TrackValue.Of(Quaternion.Normalize(new Quaternion(Any(), Any(), Any(), Any()))), () => TrackValue.Of(Any() > 0), () => TrackValue.OfName(Any() > 0 ? "one" : "two"),
        ];
        var different = 0;
        foreach (var value in kinds)
            foreach (var ease in Enum.GetValues<Ease>())
            {
                AnimationKey first = new(0.1f, value()), second = new(0.7f, value(), ease), third = new(1.3f, value(), ease), last = new(2, value(), ease);
                AnimationTrack without = TrackOf(first, second, third, last), beside = without.Copy();
                // Handles elsewhere, and on the sides of these keys that lead elsewhere, change nothing between them.
                beside.SetHandles(1, new KeyHandles(null, new KeyHandle(0.1f, 3)));
                beside.SetHandles(2, new KeyHandles(new KeyHandle(-0.1f, 3), null));
                for (var step = 1; step < 60; step++)
                {
                    float early = 0.1f + step * 0.01f, late = 1.3f + step * 0.0116f;
                    if (!IsSameToTheBit(without.Sample(early), Plain(first, second, early)) || !IsSameToTheBit(beside.Sample(early), Plain(first, second, early))
                        || !IsSameToTheBit(beside.Sample(late), Plain(third, last, late))) different++;
                }
            }
        Check(different == 0, $"to the last bit: {different} are not");
    }

    private static void ACurveGoesByItsHandles()
    {
        // From nought to ten in two seconds, slow at both ends, as a hand would draw it; then over the top.
        var track = TrackOf(new(1, TrackValue.Of(0f)), new(3, TrackValue.Of(10f), Ease.BounceIn));
        track.SetHandles(0, new KeyHandles(null, new KeyHandle(1, 0)));
        track.SetHandles(1, new KeyHandles(new KeyHandle(-1, 0), null));
        Check(track.Sample(1).Number == 0 && track.Sample(3).Number == 10, "at its keys it is their value");
        Near(5, track.Sample(2).Number, "half way in the middle");
        // With both handles in the middle of the time, a quarter along the curve is where the value is 10 times 0.15625.
        Near(1.5625f, track.Sample(1 + 2 * (3 * 0.75f * 0.75f * 0.25f * 0.5f + 3 * 0.75f * 0.0625f * 0.5f + 0.015625f)).Number, "exactly where the curve is at that time", 1e-5f);
        track.SetHandles(1, new KeyHandles(new KeyHandle(-1, 20), null));
        Check(Enumerable.Range(0, 100).Max(step => track.Sample(1 + step * 0.02f).Number) > 10.5f, "past the key's value and back to it");
        track.Update = TrackUpdate.Discrete;
        Check(track.Sample(2.9f).Number == 0, "one that steps does not bend");
    }

    private static void AMissingOneIsAThirdOfTheStraightWay()
    {
        foreach (var isIn in (bool[])[true, false])
        {
            var one = TrackOf(new(0, TrackValue.Of(-3f)), new(3, TrackValue.Of(9f), Ease.ElasticOut));
            var both = one.Copy();
            KeyHandle leaving = isIn ? new(1, 4) : new(0.4f, 11), coming = isIn ? new(-2, 1) : new(-1, -4);
            one.SetHandles(0, new KeyHandles(null, isIn ? null : leaving));
            one.SetHandles(1, new KeyHandles(isIn ? coming : null, null));
            both.SetHandles(0, new KeyHandles(null, leaving));
            both.SetHandles(1, new KeyHandles(coming, null));
            for (var step = 1; step < 30; step++) Near(both.Sample(step * 0.1f).Number, one.Sample(step * 0.1f).Number, isIn ? "with only one that comes" : "with only one that leaves", 1e-5f);
        }
        var straight = TrackOf(new(0, TrackValue.Of(-3f)), new(3, TrackValue.Of(9f), Ease.ElasticOut));
        straight.SetHandles(0, new KeyHandles(null, new KeyHandle(1, 4)));
        for (var step = 1; step < 30; step++) Near(-3 + step * 0.4f, straight.Sample(step * 0.1f).Number, "one drawn along the straight way leaves it straight", 1e-5f);
    }

    private static void TimesAreHeldBetweenTheKeys()
    {
        var far = TrackOf(new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(1f)), new(9, TrackValue.Of(0f)));
        var held = far.Copy();
        far.SetHandles(0, new KeyHandles(null, new KeyHandle(50, 0)));
        far.SetHandles(1, new KeyHandles(new KeyHandle(0.5f, 0), null));
        held.SetHandles(0, new KeyHandles(null, new KeyHandle(1, 0)));
        held.SetHandles(1, new KeyHandles(new KeyHandle(0, 0), null));
        var before = 0f;
        for (var step = 0; step <= 1000; step++)
        {
            var now = far.Sample(step * 0.001f).Number;
            Check(now >= before && now <= 1 && now == held.Sample(step * 0.001f).Number, $"time does not run back: {now} after {before}");
            before = now;
        }
        Check(far.HandlesOf(far.Keys[0]).Out == new KeyHandle(50, 0), "and what someone drew is not changed");
        var together = TrackOf(new(1, TrackValue.Of(1f)), new(1, TrackValue.Of(2f)), new(2, TrackValue.Of(3f)));
        together.SetHandles(0, new KeyHandles(null, new KeyHandle(1, 1)));
        Check(float.IsFinite(together.Sample(1).Number) && float.IsFinite(together.Sample(1.0001f).Number), "two keys at one time are no trouble");
    }

    private static void AllThatHasAWayBends()
    {
        Vector4 first = new(1, 2, 3, 0.5f), second = new(-4, 5, 6, 1), leaving = new(1, -1, 0.5f, 0.2f), coming = new(0.3f, 2, -1, 0.1f);
        foreach (var (kind, parts) in ((ValueKind, int)[])[(ValueKind.Vector2, 2), (ValueKind.Vector3, 3), (ValueKind.Vector4, 4), (ValueKind.Color, 4)])
        {
            static Vector4 Only(Vector4 value, int parts)
            {
                for (var at = parts; at < 4; at++) value[at] = 0;
                return value;
            }
            var track = TrackOf(new(0, TrackValue.Raw(kind, Only(first, parts))), new(2, TrackValue.Raw(kind, Only(second, parts))));
            track.SetHandles(0, new KeyHandles(null, new KeyHandle(0.3f, Only(leaving, parts))));
            track.SetHandles(1, new KeyHandles(new KeyHandle(-1.2f, Only(coming, parts)), null));
            for (var at = 0; at < parts; at++)
            {
                var part = TrackOf(new(0, TrackValue.Of(first[at])), new(2, TrackValue.Of(second[at])));
                part.SetHandles(0, new KeyHandles(null, new KeyHandle(0.3f, leaving[at])));
                part.SetHandles(1, new KeyHandles(new KeyHandle(-1.2f, coming[at]), null));
                for (var step = 0; step <= 20; step++)
                {
                    var value = track.Sample(step * 0.1f);
                    Check(value.Kind == kind && value.Data[at] == part.Sample(step * 0.1f).Number, $"each part of a {kind} goes its own way");
                }
            }
        }

        // A turn's handles bend how much of the way it has turned, past either end too, and it stays a turn.
        Quaternion from = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.2f), to = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.4f);
        AnimationTrack turn = TrackOf(new(0, TrackValue.Of(from)), new(2, TrackValue.Of(to))), share = TrackOf(new(0, TrackValue.Of(0f)), new(2, TrackValue.Of(1f)));
        foreach (var track in (AnimationTrack[])[turn, share])
        {
            track.SetHandles(0, new KeyHandles(null, new KeyHandle(0.5f, -0.4f)));
            track.SetHandles(1, new KeyHandles(new KeyHandle(-0.5f, 0.4f), null));
        }
        for (var step = 0; step <= 40; step++)
        {
            var angle = 0.2f + 1.2f * share.Sample(step * 0.05f).Number;
            var turned = turn.Sample(step * 0.05f);
            Check(turned.Kind == ValueKind.Rotation && MathF.Abs(turned.Rotation.Length() - 1) < 1e-5f, "a rotation still");
            Check(TrackValue.Apart(turned, TrackValue.Of(Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle))) < 1e-5f, $"turned by {angle}");
        }
        foreach (var (one, other) in ((TrackValue, TrackValue)[])[(TrackValue.Of(false), TrackValue.Of(true)), (TrackValue.OfName("one"), TrackValue.OfName("two")), (TrackValue.Of(1f), TrackValue.Of(Vector2.One))])
        {
            var plain = TrackOf(new(0, one), new(1, other));
            var bent = plain.Copy();
            bent.SetHandles(0, new KeyHandles(null, new KeyHandle(0.5f, 5)));
            for (var step = 0; step <= 10; step++) Check(bent.Sample(step * 0.1f) == plain.Sample(step * 0.1f), "what has no way between two values has none to bend");
        }
    }

    private static void HandlesStayWithTheirKeys()
    {
        KeyHandles early = new(null, new KeyHandle(0.1f, 1)), late = new(new KeyHandle(-0.2f, 2), new KeyHandle(0.2f, 3));
        var track = TrackOf(new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(1f)), new(2, TrackValue.Of(2f)));
        track.SetHandles(0, early);
        track.SetHandles(2, late);
        Check(track.HandlesOf(track.Keys[0]) == early && track.HandlesOf(track.Keys[1]).IsNone && track.HandlesOf(track.Keys[2]) == late, "each key has its own");

        track.Keys[2] = track.Keys[2] with { Time = 0.5f };
        track.SortKeys();
        Check(track.Keys[1].Time == 0.5f && track.HandlesOf(track.Keys[1]) == late, "a key that is moved takes them along");
        Check(track.SetKey(new AnimationKey(0.5f, TrackValue.Of(7f))) == 1 && track.HandlesOf(track.Keys[1]) == late && track.Keys[1].Value.Number == 7, "another value at a key leaves its handles");
        Check(track.SetKey(new AnimationKey(0.7f, TrackValue.Of(7f))) == 2 && track.HandlesOf(track.Keys[2]).IsNone && track.HandlesOf(track.Keys[0]) == early, "a new key has none");
        track.SetKey(new AnimationKey(0.5f, TrackValue.Of(Vector2.One)));
        Check(track.HandlesOf(track.Keys[1]).IsNone, "nor one of another kind, whose parts they are not");

        track.SetHandles(1, late);
        var copy = track.Copy();
        copy.SetHandles(0, late);
        copy.SetHandles(1, default);
        Check(track.HandlesOf(track.Keys[0]) == early && track.HandlesOf(track.Keys[1]) == late, "a copy's are its own");
        Check(copy.HandlesOf(copy.Keys[0]) == late && copy.HandlesOf(copy.Keys[1]).IsNone, "and changed there");

        // A key put in twice, as a copy and paste does.
        track.Keys.Add(track.Keys[0] with { Time = 5 });
        track.SetHandles(track.Keys.Count - 1, late);
        Check(track.HandlesOf(track.Keys[0]) == early && track.HandlesOf(track.Keys[^1]) == late, "a key's copy is changed alone");

        var other = TrackOf(track.Keys[^1]);
        Check(other.HandlesOf(other.Keys[0]).IsNone, "a key of another track has none here");
        other.SetHandles(0, early);
        Check(other.HandlesOf(other.Keys[0]) == early, "until it is given its own");

        var thinned = TrackOf(new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(0f)), new(2, TrackValue.Of(0f)));
        thinned.SetHandles(1, late);
        thinned.Thin(0.1f);
        Check(thinned.Keys.Count == 3, "a track with handles is not thinned, even where all its keys are alike");

        // Set again and again, as a drag does, they take no more room; and there is an end to how many there can be.
        for (var time = 0; time < 70_000; time++) thinned.SetHandles(1, new KeyHandles(new KeyHandle(-0.1f, time), null));
        Check(thinned.HandlesOf(thinned.Keys[1]).In!.Value.Value.X == 69_999 && thinned.Keys[1].Handles == 1, "the last that was set");
        for (var time = 0; time < 70_000; time++)
        {
            thinned.SetHandles(2, default);
            thinned.SetHandles(2, early);
        }
        Check(thinned.HandlesOf(thinned.Keys[2]) == early && thinned.HandlesOf(thinned.Keys[1]).In!.Value.Value.X == 69_999, "taken away and given more often than a key can count");
    }

    private const string HandText = """
        { "fluxion_animation": 1, "animations": [ { "name": "hand", "length": 2, "tracks": [
          { "target": "", "property": "Transform2D.rotation", "keys": [
            { "time": 0, "value": 0, "out": [0.25, -1.5] }, { "time": 1, "value": 3, "ease": "quad_in", "in": [-0.5, 0.125], "out": [0.5, 2] }, { "time": 2, "value": 1, "ease": "sine_out" } ] },
          { "target": "", "property": "Appearance.modulate", "keys": [ { "time": 0, "value": "#ff0000ff", "out": [0.1, -0.5, 1.5, 0.25, 0] }, { "time": 1, "value": [0, 0, 1, 1] } ] },
          { "target": "", "property": "Transform2D.x,y", "keys": [ { "time": 0, "value": [1, 2], "out": [0.1, 3, 4] }, { "time": 1, "value": [1, 2] } ] },
          { "target": "", "bone": "Hips", "property": "rotation", "keys": [ { "time": 0, "value": [0, 0, 0, 1] }, { "time": 1, "value": [0, 1, 0, 0], "in": [-0.1, 0.5] } ] } ] } ] }
        """;

    private static void FilesHoldThem()
    {
        var hand = AnimationFile.Read(HandText, "hand.anim").Find("hand")!;
        Check(hand.Tracks[0].HandlesOf(hand.Tracks[0].Keys[1]) == new KeyHandles(new KeyHandle(-0.5f, 0.125f), new KeyHandle(0.5f, 2)), "both of a number");
        Check(hand.Tracks[0].HandlesOf(hand.Tracks[0].Keys[2]).IsNone, "none where there is none");
        Check(hand.Tracks[1].HandlesOf(hand.Tracks[1].Keys[0]).Out == new KeyHandle(0.1f, new Vector4(-0.5f, 1.5f, 0.25f, 0)), "a colour's below nought and over one");
        Check(hand.Tracks[3].HandlesOf(hand.Tracks[3].Keys[1]).In == new KeyHandle(-0.1f, 0.5f), "a rotation's share of the way");
        var library = new AnimationLibrary("test.anim");
        library.Clips.Add(hand);
        var text = AnimationFile.Write(library);
        var again = AnimationFile.Read(text, "again.anim").Find("hand")!;
        for (var track = 0; track < hand.Tracks.Count; track++)
        {
            Check(HandlesIn(hand.Tracks[track]).SequenceEqual(HandlesIn(again.Tracks[track])), "written and read back");
            for (var step = 0; step <= 40; step++) Check(IsSameToTheBit(hand.Tracks[track].Sample(step * 0.05f), again.Tracks[track].Sample(step * 0.05f)), "and plays the same to the bit");
        }
        Check(AnimationFile.Write(again.InALibrary()) == text, "written again it is the same file");
        Check(!AnimationFile.Write(TrackOf(new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(1f), Ease.QuadIn)).InALibrary()).Contains("\"in\"", StringComparison.Ordinal), "a key with none is written as ever");
        Check(text.Contains("\"fluxion_animation\": 1", StringComparison.Ordinal), "in a file of the same version");
        Check(hand.Copy().Tracks[0].HandlesOf(hand.Copy().Tracks[0].Keys[0]) == hand.Tracks[0].HandlesOf(hand.Tracks[0].Keys[0]), "a copy of the clip has them");
    }

    private static void AWrongOneIsPassedOver()
    {
        foreach (var wrong in (string[])["0.5", "[]", "[0.1]", "[0.1, 1, 2]", "[0.1, \"far\"]", "null", "{ \"time\": 1 }"])
        {
            var library = AnimationFile.Read($$"""
                { "fluxion_animation": 1, "animations": [ { "name": "hand", "length": 1, "tracks": [ { "target": "", "property": "Transform2D.rotation",
                  "keys": [ { "time": 0, "value": 0, "out": {{wrong}} }, { "time": 1, "value": 4, "ease": "quad_in" } ] } ] } ] }
                """, "wrong.anim");
            var track = library.Find("hand")!.Tracks[0];
            Check(track.Keys.Count == 2 && track.Sample(0.5f).Number == 1, $"{wrong} is no handle, and the key is there by its ease");
        }
        var flag = AnimationFile.Read("""
            { "fluxion_animation": 1, "animations": [ { "name": "hand", "length": 1, "tracks": [ { "target": "", "property": "Appearance.visible", "keys": [ { "time": 0, "value": true, "out": [0.1, 1] } ] } ] } ] }
            """, "flag.anim").Find("hand")!.Tracks[0];
        Check(flag.HandlesOf(flag.Keys[0]).IsNone, "a flag has none");
    }

    private static void SamplingLeavesNoGarbage()
    {
        var hand = AnimationFile.Read(HandText, "hand.anim").Find("hand")!;
        var sum = 0f;
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var track in CollectionsMarshal.AsSpan(hand.Tracks))
        {
            var cursor = 0;
            for (var step = 0; step < 1000; step++) sum += track.Sample(step * 0.002f, ref cursor).Data.X;
        }
        Check(GC.GetAllocatedBytesForCurrentThread() == before && float.IsFinite(sum), "no garbage");
    }

    private static List<KeyHandles> HandlesIn(AnimationTrack track) => track.Keys.ConvertAll(key => track.HandlesOf(key));

    private static AnimationLibrary InALibrary(this AnimationClip clip)
    {
        var library = new AnimationLibrary("test.anim");
        library.Clips.Add(clip);
        return library;
    }

    private static AnimationLibrary InALibrary(this AnimationTrack track)
    {
        var clip = new AnimationClip("one");
        clip.Tracks.Add(track);
        return clip.InALibrary();
    }
}
