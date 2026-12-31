// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Clips;
using Fluxion.Core.Spatial;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Keys that hold, rotations by angles, and few keys in place of many.</summary>
internal static class ReductionTests
{
    private const float Rate = 48;
    /// <summary>Many more times than there are keys: what is wrong between two of them is seen too.</summary>
    private const int Looks = 4000;

    public static void Run()
    {
        AKeyHolds();
        RotationsByAngles();
        AnglesStayNearOnes();
        FewKeysGoTheSameWay();
        WhatLeapsLeaps();
        AStrangeWayStays();
        WhatWasSeenNowAndThenGoesInBows();
        AnglesTakeFewer();
        AllowancesAreByWhatAFieldIs();
        FilesHaveThem();
    }

    private static AnimationTrack Sampled(Func<float, TrackValue> value, float seconds, string property = "")
    {
        var track = new AnimationTrack("", property);
        for (var frame = 0; frame <= seconds * Rate; frame++) track.Keys.Add(new(frame / Rate, value(frame / Rate)));
        return track;
    }

    /// <summary>How far the two are apart at most, in what they hold; of rotations in degrees.</summary>
    private static float Apart(AnimationTrack one, AnimationTrack other, Func<TrackValue, float>? allowed = null)
    {
        var (most, end) = (0f, one.Keys[^1].Time);
        for (var look = 0; look <= Looks; look++)
        {
            var (first, second) = (one.Sample(end * look / Looks), other.Sample(end * look / Looks));
            var apart = first.Kind == ValueKind.Rotation
                ? float.RadiansToDegrees(4 * MathF.Asin(MathF.Min(MathF.Min((first.Data - second.Data).Length(), (first.Data + second.Data).Length()) / 2, 1)))
                : (first.Data - second.Data).Length();
            most = MathF.Max(most, apart / (allowed?.Invoke(first) ?? 1));
        }
        return most;
    }

    private static void AKeyHolds()
    {
        foreach (var kind in (TrackValue[])[TrackValue.Of(3f), TrackValue.Of(Quaternion.CreateFromAxisAngle(Vector3.UnitY, 2)), TrackValue.Of(true)])
        {
            var before = kind.Kind switch { ValueKind.Rotation => TrackValue.Of(Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f)), ValueKind.Flag => TrackValue.Of(false), _ => TrackValue.Of(1f) };
            var track = new AnimationTrack("", "");
            track.Keys.AddRange([new(0, before), new(1, kind, Ease.Hold), new(2, before)]);
            track.SetHandles(0, new KeyHandles(null, new KeyHandle(0.3f, 5)));
            Check(track.Sample(0.999f) == before, $"what was there stays to the last bit until the key that holds: {kind.Kind}");
            Near(0, (track.Sample(1).Data - kind.Data).Length(), "and there it is what that says");
            if (kind.Kind == ValueKind.Number) Near(2, track.Sample(1.5f).Number, "and the next is gone to as ever");
        }
        Check(Easing.Parse("hold") == Ease.Hold && Easing.NameOf(Ease.Hold) == "hold" && Easing.Apply(Ease.Hold, 0.99f) == 0 && Easing.Apply(Ease.Hold, 1) == 1, "it has a name");
    }

    private static void RotationsByAngles()
    {
        // One and a half turns between two keys, while it nods.
        var track = new AnimationTrack("", "Transform3D.rotation") { Angles = true };
        track.Keys.AddRange([new(0, TrackValue.Of(new Vector3(0, 0, 0))), new(3, TrackValue.Of(new Vector3(30, 540, 0)))]);
        foreach (var (time, degrees) in ((float, Vector3)[])[(1, new(10, 180, 0)), (1.5f, new(15, 270, 0)), (2.5f, new(25, 450, 0))])
        {
            var turned = track.Sample(time);
            Check(turned.Kind == ValueKind.Rotation && MathF.Abs(Quaternion.Dot(turned.Rotation, new Transform3D { RotationDegrees = degrees }.Rotation)) > 0.999999f, $"at {time} s it is turned {degrees}");
        }
        track.SetHandles(0, new KeyHandles(null, new KeyHandle(1, new Vector4(20, 180, 0, 0))));
        var between = new Transform3D { Rotation = track.Sample(1.5f).Rotation }.RotationDegrees;
        Check(between.X > 16 && MathF.Abs(MathF.Abs(between.Y) - 90) < 0.1f, $"each angle has a curve of its own: {between}");
        Check(track.Copy().Angles, "a copy is by angles too");
    }

    private static void AnglesStayNearOnes()
    {
        var chance = new Random(5);
        Vector3 near = new(20, 700, -340), given = near;
        var worst = 0f;
        for (var step = 0; step < 5000; step++)
        {
            given += new Vector3(chance.NextSingle() - 0.48f, chance.NextSingle() - 0.3f, chance.NextSingle() - 0.55f) * 6;
            var rotation = RotationAngles.ToRotation(given);
            var angles = RotationAngles.ToDegrees(rotation, near);
            worst = MathF.Max(worst, (angles - near).Length());
            Check(MathF.Abs(Quaternion.Dot(RotationAngles.ToRotation(angles), rotation)) > 0.99999f, $"{angles} is the same turn as {given}");
            near = angles;
        }
        Check(worst < 30, $"no angle leaps, also over the top: {worst:0.0} degrees at most");
        Near(90, RotationAngles.ToDegrees(RotationAngles.ToRotation(new(90, 30, 10)), new(88, 33, 11)).X, "straight up stays straight up", 0.5f);
    }

    private static void FewKeysGoTheSameWay()
    {
        const float Seconds = 12;
        var way = Sampled(time => TrackValue.Of(new Vector3(MathF.Sin(time) * 2, 1.6f + 0.05f * MathF.Sin(time * 5), time * 0.7f)), Seconds, "Transform3D.position");
        var few = KeyReduction.Reduce(way, new(0.0005f), rate: 24);
        var (furthest, when) = KeyReduction.FurthestApart(way, few);
        Check(furthest is > 0.0001f and < 0.00051f && MathF.Abs((way.Sample(when).Vector3 - few.Sample(when).Vector3).Length() - furthest) < 1e-6f, $"where it is off most is told: {furthest} at {when}");
        Check(Apart(way, few) <= 0.00051f, $"half a millimetre off at most: {Apart(way, few)}");
        Check(few.Keys.Count < way.Keys.Count / 8, $"{way.Keys.Count} keys are {few.Keys.Count}");
        Check(few.Keys.All(key => MathF.Abs(key.Time * 24 - MathF.Round(key.Time * 24)) < 0.03f), "on whole frames");
        Check(way.Keys.Count == (int)(Seconds * Rate) + 1 && way.Keys[3].Handles == 0, "the old one is as it was");

        var turn = Sampled(time => TrackValue.Of(RotationAngles.ToRotation(new(20 * MathF.Sin(time), 60 * time, 0))), Seconds);
        few = KeyReduction.Reduce(turn, new(0.02f));
        Check(Apart(turn, few) <= 0.0205f, $"a fiftieth of a degree off at most: {Apart(turn, few)}");
        Check(few.Keys.Count < turn.Keys.Count / 3, $"{turn.Keys.Count} rotations are {few.Keys.Count}");

        // A lamp that flickers down to nothing: what is dark stays dark.
        var lamp = Sampled(time => TrackValue.Of(800 * MathF.Pow(MathF.Max(MathF.Sin(time * 3), 0), 4)), Seconds, "PointLight3D.intensity");
        var allowance = new KeyAllowances().Of(lamp, "lm", isScale: false);
        few = KeyReduction.Reduce(lamp, allowance);
        Check(Apart(lamp, few, value => allowance.Least + allowance.Share * value.Number) <= 1.02f && few.Keys.Count < lamp.Keys.Count / 3, $"{lamp.Keys.Count} keys of a lamp are {few.Keys.Count}");

        var still = Sampled(static _ => TrackValue.Of(4f), 2);
        Check(KeyReduction.Reduce(still, new(0.1f)).Keys is [{ Time: 0 }], "what never moves has one key");
        var straight = Sampled(static time => TrackValue.Of(4 * time), 2);
        few = KeyReduction.Reduce(straight, new(0.01f));
        Check(few.Keys.Count == 2 && few.Keys.All(static key => key.Handles == 0), "what goes straight has two, and no handles");
    }

    private static void WhatLeapsLeaps()
    {
        // It goes to one, is set down at five, holds there, and goes on from two.
        var track = new AnimationTrack("", "");
        track.Keys.AddRange([new(0, TrackValue.Of(0f)), new(0.5f, TrackValue.Of(0.5f)), new(1, TrackValue.Of(1f)), new(1, TrackValue.Of(5f)), new(1.5f, TrackValue.Of(5f), Ease.Hold), new(2, TrackValue.Of(5f), Ease.Hold),
            new(3, TrackValue.Of(2f), Ease.Hold), new(4, TrackValue.Of(3f)), new(5, TrackValue.Of(4f))]);
        var few = KeyReduction.Reduce(track, new(0.001f));
        Check(Apart(track, few) < 0.001f && few.Sample(0.9999f).Number < 1.01f && few.Sample(1).Number == 5 && few.Sample(2.999f).Number == 5, "every leap is where it was");
        Check(few.Keys.Count < track.Keys.Count, $"{track.Keys.Count} keys are {few.Keys.Count}");
        var steps = Sampled(static time => TrackValue.Of(time < 1), 2);
        few = KeyReduction.Reduce(steps, new(0));
        Check(few.Keys.Count == 2 && Apart(steps, few) == 0, "a switch keeps the keys that switch it");
        var names = Sampled(static time => TrackValue.Of(MathF.Floor(time * 2)), 3);
        names.Update = TrackUpdate.Discrete;
        few = KeyReduction.Reduce(names, new(0.01f));
        Check(few.Keys.Count == 7 && few.Update == TrackUpdate.Discrete && Apart(names, few) == 0, "so does a track that steps");
    }

    /// <summary>A ball that a game drew sixty times a second: it falls, bounces and rolls, and turns meanwhile.</summary>
    private static void WhatWasSeenNowAndThenGoesInBows()
    {
        const int Rate = 60, Frames = 121, Hitch = 8;
        static float Height(float time) => time < 0.5f ? 5 - 20 * time * time : time < 1.5f ? 10 * (time - 0.5f) * (1.5f - time) : 0;
        var (places, turns) = (new AnimationTrack("", ""), new AnimationTrack("", ""));
        for (var frame = 0; frame < Frames; frame++)
        {
            var time = frame / (float)Rate;
            // Now and then a frame is late, and two steps lie between it and the one before.
            if (frame % Hitch == Hitch - 1) continue;
            places.Keys.Add(new(time, TrackValue.Of(new Vector3(time, Height(time), 0)), Ease.Linear));
            turns.Keys.Add(new(time, TrackValue.Of(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, time * time)), Ease.Linear));
        }
        var allowances = new KeyAllowances();
        Check(KeyReduction.Reduce(places, new KeyAllowance(allowances.Place), Rate).Keys.Count > 30, "straight on from frame to frame it has many corners");
        foreach (var (many, allowed) in ((AnimationTrack, float)[])[(places, allowances.Place), (turns, allowances.Angle)])
        {
            var (few, cursor) = (KeyReduction.Reduce(many, new KeyAllowance(allowed), Rate, isSeenAtKeys: true), 0);
            Check(few.Keys.Count <= 6, $"what fell in bows has keys where it bounced, and not {few.Keys.Count}");
            var off = many.Keys.Max(key => ApartOf(key.Value, few.Sample(key.Time, ref cursor)));
            Check(off <= allowed * 1.05f, $"and is where it was seen: {off} from there");
        }

        // By the way between two rotations: a cosine says nothing of so small an angle.
        static float ApartOf(TrackValue seen, TrackValue now) => (seen.Data - now.Data).Length() is var way && seen.Kind == ValueKind.Rotation ? float.RadiansToDegrees(4 * MathF.Asin(way / 2)) : way;
    }

    private static void AStrangeWayStays()
    {
        var track = new AnimationTrack("", "");
        track.Keys.AddRange([new(0, TrackValue.Of(0f)), new(1, TrackValue.Of(1f), Ease.ElasticOut), new(2, TrackValue.Of(0f), Ease.BounceOut), new(3, TrackValue.Of(3f)), new(4, TrackValue.Of(1f))]);
        track.SetHandles(3, new KeyHandles(null, new KeyHandle(0.9f, 4)));
        var few = KeyReduction.Reduce(track, new(0.0001f));
        Check(Apart(track, few) <= 0.00011f, $"a way that no one curve goes is as it was: {Apart(track, few)}");
        Check(few.Keys[1].Ease == Ease.ElasticOut, "by the name that it had");
    }

    private static void AnglesTakeFewer()
    {
        // A head that nods while it turns, and a turn of 540 degrees at an even speed with keys at every 120.
        var nods = Sampled(time => TrackValue.Of(RotationAngles.ToRotation(new(15 * MathF.Sin(time * 4), 40 * time, 5 * MathF.Sin(time * 3)))), 9);
        var few = KeyReduction.Reduce(nods, new(0.02f));
        var angles = KeyReduction.InAngles(nods, new(0.02f));
        Check(angles.Angles && Apart(nods, angles) <= 0.03f && angles.Keys.Count < few.Keys.Count, $"{nods.Keys.Count} rotations are {few.Keys.Count}, and {angles.Keys.Count} by angles, {Apart(nods, angles)} off");
        var stage = new AnimationTrack("", "Transform3D.rotation");
        for (var key = 0; key <= 5; key++) stage.Keys.Add(new(key * 0.8f, TrackValue.Of(RotationAngles.ToRotation(new(0, key * 108, 0)))));
        angles = KeyReduction.InAngles(stage, new(0.02f));
        Check(angles.Keys.Count == 2 && MathF.Abs(angles.Keys[1].Value.Vector3.Y - 540) < 0.01f && Apart(stage, angles) <= 0.03f, $"a turn and a half has two keys: {angles.Keys[^1].Value}");
        var back = KeyReduction.InRotations(angles, new(0.02f));
        Check(!back.Angles && Apart(stage, back) <= 0.04f, $"and can be rotations again: {Apart(stage, back)}");
        // A door that somebody has swung with a few keys has the same ones by angles, and by itself again.
        var door = new AnimationTrack("", "Transform3D.rotation");
        foreach (var (time, turn, ease) in ((float, float, Ease)[])[(0, 0, Ease.Linear), (1.2f, 90, Ease.SineInOut), (4, 0, Ease.BounceOut)]) door.Keys.Add(new(time, TrackValue.Of(RotationAngles.ToRotation(new(0, turn, 0))), ease));
        angles = KeyReduction.InAngles(door, new(0.02f), 30);
        back = KeyReduction.InRotations(angles, new(0.02f), 30);
        Check(angles.Keys.Count == 3 && angles.Keys[1] is { Time: 1.2f, Ease: Ease.SineInOut } && MathF.Abs(angles.Keys[1].Value.Vector3.Y - 90) < 0.01f && back.Keys.Count == 3 && back.Keys[2].Ease == Ease.BounceOut, "keys stay where they were set");
    }

    private static void AllowancesAreByWhatAFieldIs()
    {
        var allowances = new KeyAllowances();
        AnimationTrack Of(string property, TrackValue value) => new("", property) { Keys = { new(0, value) } };
        Check(allowances.Of(Of("Transform3D.position", TrackValue.Of(Vector3.One))) == new KeyAllowance(allowances.Place), "a place is in metres");
        Check(allowances.Of(Of("Transform2D.rotation", TrackValue.Of(1f))) == new KeyAllowance(float.DegreesToRadians(allowances.Angle)), "an angle is said in degrees, and held in radians");
        Check(allowances.Of(Of("Transform3D.rotation", TrackValue.Of(Quaternion.Identity))) == new KeyAllowance(allowances.Angle), "a rotation is measured in degrees");
        Check(allowances.Of(Of("Transform3D.scale", TrackValue.Of(Vector3.One))).Share == allowances.Scale, "a scale by its share");
        var bone = Of("position", TrackValue.Of(Vector3.One));
        bone.Bone = "Hips";
        Check(allowances.Of(bone) == new KeyAllowance(allowances.Place) && allowances.Nearer(4).Of(bone) == new KeyAllowance(allowances.Place / 4), "a bone's place too, and nearer for a camera's");
    }

    private static void FilesHaveThem()
    {
        var library = new AnimationLibrary("test.anim");
        var clip = new AnimationClip("turn") { Length = 3 };
        var track = new AnimationTrack("", "Transform3D.rotation") { Angles = true };
        track.Keys.AddRange([new(0, TrackValue.Of(Vector3.Zero)), new(1, TrackValue.Of(new Vector3(0, 540, 0))), new(2, TrackValue.Of(Vector3.Zero), Ease.Hold)]);
        track.SetHandles(1, new KeyHandles(new KeyHandle(-0.2f, new Vector4(1, 2, 3, 0)), null));
        clip.Tracks.Add(track);
        library.Clips.Add(clip);
        var text = AnimationFile.Write(library);
        var read = AnimationFile.Read(text, "test.anim").Clips[0].Tracks[0];
        Check(read.Angles && read.Keys.SequenceEqual(track.Keys) && read.HandlesOf(read.Keys[1]) == track.HandlesOf(track.Keys[1]) && AnimationFile.Write(AnimationFile.Read(text, "test.anim")) == text, "a clip's file keeps angles and holds");
    }
}
