// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer3D;
using static Fluxion.Timelines.Tests.Checks;

namespace Fluxion.Timelines.Tests;

/// <summary>Hands and feet that hold a place while the rest of a figure goes on.</summary>
internal static class LimbTests
{
    /// <summary>In metres, for a limb a metre long.</summary>
    private const float Within = 0.001f;
    private const int Hip = 0, Upper = 1, Lower = 2, Hand = 3, Held = 4;

    public static void Run()
    {
        HoldsWhileTheBodyGoes();
        TurnsItsEnd();
        PointsItsJoint();
        IsDoneInPart();
        HoldsOnToWhatMoves();
        HoldsOnToAnotherLimb();
        WalksOnFourLegs();
        MovesACrane();
        TurnsABoneAlone();
        SkipsBonesBetween();
        ShakesAHand();
        IsSeenByOthers();
        HasAWay();
        IsBoundAnewWithItsParts();
        GivesAllBack();
        TellsWhatIsWrong();
    }

    /// <summary>Hip, upper arm, lower arm, hand and what is in it: the arm hangs down half a metre and half a metre, bent a little.</summary>
    internal static Entity Figure(Game game, string name, Vector3 position, float scale = 1)
    {
        var figure = game.Spawn(name, new Transform3D { Position = position, Scale = new Vector3(scale) });
        figure.Add(Skeleton3D.Of(game.Application.Resources.Add($"bones of {name}", new Skeleton(
        [
            new Bone("hip") { Rest = BoneTransform.At(new Vector3(0, 1, 0)) },
            new Bone("upper", Hip) { Rest = new(new Vector3(0.2f, 0.4f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f), Vector3.One) },
            new Bone("lower", Upper) { Rest = BoneTransform.At(new Vector3(0, -0.5f, -0.05f)) },
            new Bone("hand", Lower) { Rest = BoneTransform.At(new Vector3(0, -0.5f, 0.05f)) },
            new Bone("held", Hand) { Rest = BoneTransform.At(new Vector3(0, -0.1f, 0)) },
        ]))));
        return figure;
    }

    private static BoneTransform At(Game game, Entity figure, int bone) => game.World.ModuleOrAdd<AvatarWorld>().WorldOf(new BoneAt(figure.Id, bone))!.Value;

    private static LimbTrack Limb(string id, string role, params (float Time, Vector3 Place)[] keys)
    {
        var made = new LimbTrack { Id = id, Role = role, Bone = "hand" };
        made.Keys.AddRange(keys.Select(static key => TimelineKey.Of(key.Time, key.Place)));
        return made;
    }

    private static PropertyTrack Moves(string role, Vector3 from, Vector3 to) =>
        new("Transform3D.position") { Id = $"moves {role}", Role = role, Keys = { TimelineKey.Of(0, from), TimelineKey.Of(1, to) } };

    private static Timeline Of(Dictionary<string, Entity> roles, params TimelineTrack[] tracks)
    {
        var made = new Timeline { Length = 1 };
        made.Tracks.AddRange(tracks);
        foreach (var (name, entity) in roles) WayTests.Give(made, name, entity);
        return made;
    }

    private static void Same(Vector3 value, Vector3 expected, string what, float within = Within) => Check(Vector3.Distance(value, expected) <= within, $"{what}: {value} is not {expected}");

    private static void HoldsWhileTheBodyGoes()
    {
        foreach (var scale in (float[])[1, 0.01f, 3])
        {
            using var game = new Game();
            var figure = Figure(game, "figure", Vector3.Zero, scale);
            var place = scale * new Vector3(0.3f, 0.7f, 0.3f);
            var leans = new PropertyTrack("rotation") { Id = "leans", Role = "figure", Bone = "hip", Keys = { TimelineKey.Of(0, Quaternion.Identity), TimelineKey.Of(1, Quaternion.CreateFromYawPitchRoll(0.5f, 0.3f, 0.1f)) } };
            using var pose = new TimelinePose(game.Application, game.World);
            var timeline = Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, place)), Moves("figure", Vector3.Zero, scale * new Vector3(0, -0.1f, 0.3f)), leans);
            for (var time = 0f; time <= 1; time += 0.1f)
            {
                pose.Show(timeline, default, time);
                Same(At(game, figure, Hand).Translation, place, $"the hand stays at {time} s, at {scale} times the size", scale * Within);
            }
            Check(pose.Problems.Count == 0 && At(game, figure, Upper).Translation.Z > scale * 0.2f, "while the shoulder goes on");
        }
    }

    private static void TurnsItsEnd()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        var turned = Quaternion.CreateFromYawPitchRoll(1, 0.5f, 0.2f);
        var turn = new LimbTrack { Id = "turn", Part = LimbPart.Turn, PartOf = "hand", Keys = { TimelineKey.Of(0, turned) } };
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["figure"] = figure }, Moves("figure", Vector3.Zero, 0.2f * Vector3.UnitX), Limb("hand", "figure", (0, new Vector3(0.3f, 0.7f, 0.3f))), turn), default, 0.7f);
        Check(MathF.Abs(Quaternion.Dot(At(game, figure, Hand).Rotation, turned)) > 0.99999f, "the hand is turned as is said");
        Same(At(game, figure, Held).Translation, new Vector3(0.3f, 0.7f, 0.3f) + Vector3.Transform(new Vector3(0, -0.1f, 0), turned), "with what is in it");
        turn = new LimbTrack { Id = "turn", Part = LimbPart.Turn, PartOf = "hand", Angles = true, Keys = { new TimelineKey(0, "[0, 0, 0]"), new TimelineKey(1, "[0, 360, 0]") } };
        pose.Show(Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, new Vector3(0.3f, 0.7f, 0.3f))), turn), default, 0.25f);
        Check(MathF.Abs(Quaternion.Dot(At(game, figure, Hand).Rotation, Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2))) > 0.99999f, "also by angles");
    }

    private static void PointsItsJoint()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        figure.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        var place = new Vector3(0, 0.8f, -0.2f);
        var joint = new LimbTrack { Id = "joint", Part = LimbPart.Joint, PartOf = "hand", Keys = { TimelineKey.Of(0, Vector3.UnitZ), TimelineKey.Of(1, -Vector3.UnitZ) } };
        using var pose = new TimelinePose(game.Application, game.World);
        foreach (var (time, side) in ((float, float)[])[(0, 1), (1, -1)])
        {
            pose.Show(Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, place)), joint), default, time);
            var elbow = At(game, figure, Lower).Translation - (At(game, figure, Upper).Translation + place) / 2;
            // The figure looks along X now.
            Check(side * elbow.X > 0.2f && MathF.Abs(elbow.Z) < 0.1f, $"the elbow points as the figure sees it: {elbow}");
            Same(At(game, figure, Hand).Translation, place, "and the hand stays");
        }
    }

    private static void IsDoneInPart()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        var (rest, place) = (At(game, figure, Hand).Translation, new Vector3(0.3f, 0.7f, 0.3f));
        var weight = new LimbTrack { Id = "weight", Part = LimbPart.Weight, PartOf = "hand", Keys = { TimelineKey.Of(0, 1f), TimelineKey.Of(1, 0f) } };
        var timeline = Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, place)), weight);
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(timeline, default, 0);
        Same(At(game, figure, Hand).Translation, place, "a whole weight has it there");
        pose.Show(timeline, default, 0.5f);
        Same(At(game, figure, Hand).Translation, (rest + place) / 2, "half of it half way there");
        pose.Show(timeline, default, 1);
        Check(At(game, figure, Hand).Translation == rest, "and none leaves it to the byte");
    }

    private static void HoldsOnToWhatMoves()
    {
        using var game = new Game();
        var (figure, rail) = (Figure(game, "figure", Vector3.Zero), game.Spawn("rail", new Transform3D { Position = new Vector3(0, 0.7f, 0.3f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.3f) }));
        var limb = Limb("hand", "figure", (0, new Vector3(0.1f, 0, 0)));
        limb.On = "rail";
        var turn = new LimbTrack { Id = "turn", Part = LimbPart.Turn, PartOf = "hand", Keys = { TimelineKey.Of(0, Quaternion.Identity) } };
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["figure"] = figure, ["rail"] = rail }, limb, turn, Moves("rail", new Vector3(0, 0.7f, 0.3f), new Vector3(0.3f, 0.9f, 0.2f))), default, 0.5f);
        var held = rail.Get<Transform3D>().Value;
        Same(At(game, figure, Hand).Translation, held.Position + Vector3.Transform(new Vector3(0.1f, 0, 0), held.Rotation), "a hand goes with the rail that it holds");
        Check(MathF.Abs(Quaternion.Dot(At(game, figure, Hand).Rotation, held.Rotation)) > 0.99999f, "and is turned with it");
    }

    private static void HoldsOnToAnotherLimb()
    {
        using var game = new Game();
        var (one, other) = (Figure(game, "one", Vector3.Zero), Figure(game, "other", new Vector3(0, 0, 0.6f)));
        var follows = Limb("shakes", "other", (0, new Vector3(0, 0.05f, 0)));
        (follows.On, follows.OnBone) = ("one", "hand");
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["one"] = one, ["other"] = other }, Limb("hand", "one", (0, new Vector3(0.3f, 0.8f, 0.3f)), (1, new Vector3(0.3f, 1, 0.3f))), follows), default, 0.5f);
        Same(At(game, other, Hand).Translation, At(game, one, Hand).Apply(new Vector3(0, 0.05f, 0)), "a hand holds another that a track holds in turn");
    }

    private static void WalksOnFourLegs()
    {
        using var game = new Game();
        var animal = game.Spawn("animal", new Transform3D());
        var bones = new List<Bone> { new("body") { Rest = BoneTransform.At(new Vector3(0, 0.8f, 0)) } };
        var (tracks, feet) = (new List<TimelineTrack> { Moves("animal", Vector3.Zero, new Vector3(0, 0, 0.3f)) }, new List<(int Bone, Vector3 Place)>());
        foreach (var (name, side, along) in ((string, float, float)[])[("front left", 0.2f, 0.4f), ("front right", -0.2f, 0.4f), ("hind left", 0.2f, -0.4f), ("hind right", -0.2f, -0.4f)])
        {
            // A hind leg bends the other way than one in front.
            var bend = along > 0 ? -0.08f : 0.08f;
            bones.Add(new Bone($"{name} thigh", 0) { Rest = BoneTransform.At(new Vector3(side, 0, along)) });
            bones.Add(new Bone($"{name} shin", bones.Count - 1) { Rest = BoneTransform.At(new Vector3(0, -0.45f, bend)) });
            bones.Add(new Bone($"{name} paw", bones.Count - 1) { Rest = BoneTransform.At(new Vector3(0, -0.4f, -bend)) });
            feet.Add((bones.Count - 1, new Vector3(side, 0, along)));
            var limb = Limb(name, "animal", (0, feet[^1].Place));
            limb.Bone = $"{name} paw";
            tracks.Add(limb);
        }
        animal.Add(Skeleton3D.Of(game.Application.Resources.Add("an animal's bones", new Skeleton([.. bones]))));
        using var pose = new TimelinePose(game.Application, game.World);
        var timeline = Of(new() { ["animal"] = animal }, [.. tracks]);
        for (var time = 0f; time <= 0.5f; time += 0.1f)
        {
            pose.Show(timeline, default, time);
            foreach (var (bone, place) in feet) Same(At(game, animal, bone).Translation, place, $"{bones[bone].Name} stays on the ground at {time} s");
        }
        Check(At(game, animal, feet[0].Bone - 1).Translation.Z < 0.4f && At(game, animal, feet[2].Bone - 1).Translation.Z > -0.4f, "each knee bends to the side that it did");
    }

    private static void MovesACrane()
    {
        using var game = new Game();
        var (mast, boom, arm, hook) = (game.Spawn("mast", new Transform3D { Position = new Vector3(4, 0, 0) }), game.Spawn("boom", new Transform3D { Position = new Vector3(0, 2, 0) }),
            game.Spawn("arm", new Transform3D { Position = new Vector3(0, 3, 0.2f) }), game.Spawn("hook", new Transform3D { Position = new Vector3(0, 3, -0.2f) }));
        boom.SetParent(mast);
        arm.SetParent(boom);
        hook.SetParent(arm);
        var limb = Limb("hook", "hook", (0, new Vector3(6, 3, 1)), (1, new Vector3(7, 1, 2)));
        limb.Bone = "";
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["hook"] = hook }, limb), default, 1);
        Same(At(game, hook, -1).Translation, new Vector3(7, 1, 2), "a machine of entities reaches too", 0.003f);
        Same(At(game, boom, -1).Translation, new Vector3(4, 2, 0), "and stands where it stood");
    }

    private static void TurnsABoneAlone()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        var limb = Limb("neck", "figure", (0, new Vector3(5, 1, 0)));
        limb.Bone = "upper";
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["figure"] = figure }, limb), default, 0);
        var way = Vector3.Normalize(At(game, figure, Upper).Translation - At(game, figure, Hip).Translation);
        Check(pose.Problems.Count == 0 && way.X > 0.9999f, $"a bone with one above it is turned to the place: {way}");
    }

    private static void SkipsBonesBetween()
    {
        using var game = new Game();
        var figure = game.Spawn("figure", new Transform3D());
        figure.Add(Skeleton3D.Of(game.Application.Resources.Add("twisted bones", new Skeleton(
        [
            new Bone("upper"), new Bone("upper twist", 0) { Rest = BoneTransform.At(new Vector3(0, -0.25f, 0)) }, new Bone("lower", 1) { Rest = BoneTransform.At(new Vector3(0, -0.25f, 0.05f)) },
            new Bone("lower twist", 2) { Rest = BoneTransform.At(new Vector3(0, -0.25f, 0)) }, new Bone("hand", 3) { Rest = BoneTransform.At(new Vector3(0, -0.25f, -0.05f)) },
        ]))));
        var limb = Limb("hand", "figure", (0, new Vector3(0.4f, -0.5f, 0)));
        (limb.Middle, limb.Top) = ("lower", "upper");
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["figure"] = figure }, limb), default, 0);
        Same(At(game, figure, 4).Translation, new Vector3(0.4f, -0.5f, 0), "a limb with bones between its joints is bent at those that are named");
        Check(game.World.ModuleOrAdd<SkeletonPoses>().Of(figure.Id)!.Locals[1].Rotation == Quaternion.Identity, "and nowhere else");
    }

    private static void ShakesAHand()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        var rest = At(game, figure, Hand).Translation;
        var limb = new LimbTrack { Id = "shake", Role = "figure", Bone = "hand", Over = TrackOver.Add, Noise = new TrackNoise("0.02") };
        using var pose = new TimelinePose(game.Application, game.World);
        var timeline = Of(new() { ["figure"] = figure }, limb);
        var farthest = 0f;
        for (var time = 0f; time < 1; time += 0.05f)
        {
            pose.Show(timeline, default, time);
            farthest = MathF.Max(farthest, Vector3.Distance(At(game, figure, Hand).Translation, rest));
        }
        Check(farthest is > 0.003f and < 0.05f, $"a hand shakes about where it is, without a key: by {farthest} m");
    }

    private static void IsSeenByOthers()
    {
        using var game = new Game();
        var (camera, figure, ring) = (game.Spawn("camera", new Transform3D { Position = new Vector3(0.3f, 0.7f, 5) }), Figure(game, "figure", Vector3.Zero), game.Spawn("ring", new Transform3D()));
        camera.Add(new DepthOfField3D());
        ring.SetParent(figure);
        ring.Add(BoneAttachment3D.Of("hand"));
        var focus = new FocusTrack { Id = "focus", Role = "camera", Blocks = { new FocusBlock { Target = "ring" } } };
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["camera"] = camera, ["figure"] = figure, ["ring"] = ring }, focus, Limb("hand", "figure", (0, new Vector3(0.3f, 0.7f, 0.4f)))), default, 0);
        Near(camera.Get<DepthOfField3D>().Value.FocusDistance, 4.6f, "a lens is sharp on a ring where the held hand has it", 0.002f);
    }

    private static void HasAWay()
    {
        using var game = new Game();
        var (figure, rail) = (Figure(game, "figure", Vector3.Zero), game.Spawn("rail", new Transform3D()));
        var limb = Limb("hand", "figure", (0, Vector3.Zero), (1, new Vector3(0.1f, 0, 0)));
        limb.On = "rail";
        using var pose = new TimelinePose(game.Application, game.World);
        pose.Show(Of(new() { ["figure"] = figure, ["rail"] = rail }, limb, Moves("rail", new Vector3(0.2f, 0.7f, 0.3f), new Vector3(0.2f, 0.9f, 0.3f))), default, 0);
        var way = new WayPoint[2];
        Check(pose.TryWay(new BoneAt(figure.Id, Hand), [0.5f, 1], way, new BoneAt(rail.Id)), "a held hand has a way");
        Same(way[0].Place, new Vector3(0.25f, 0.8f, 0.3f), "with the rail that it holds");
        Same(Vector3.Transform(new Vector3(0.1f, 0, 0), way[1].Around), way[1].Place, "in which its keys are told");
        Check(pose.TryWay(new BoneAt(figure.Id, Hand), [1], way, default(BoneAt)) && way[0].Around == Matrix4x4.Identity, "or in the scene");
        Check(pose.LimbOf("hand") is { Top.Bone: Upper, End.Bone: Hand } held && held.On == new BoneAt(rail.Id) && held.Figure == new BoneAt(figure.Id) && pose.LimbOf("rail") is null, "and its bones can be asked for");
    }

    private static void IsBoundAnewWithItsParts()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        var (rest, place) = (At(game, figure, Hand).Translation, new Vector3(0.3f, 0.7f, 0.3f));
        var limb = Limb("hand", "figure", (0, place));
        LimbTrack Weight(float value) => new() { Id = "weight", Part = LimbPart.Weight, PartOf = "hand", Keys = { TimelineKey.Of(0, value) } };
        using var pose = new TimelinePose(game.Application, game.World);
        Dictionary<string, Entity> roles = new() { ["figure"] = figure };
        pose.Show(Of(roles, limb), default, 0);
        pose.Show(Of(roles, limb, Weight(0)), default, 0);
        Same(At(game, figure, Hand).Translation, rest, "a weight that a tool adds is there at once");
        pose.Show(Of(roles, limb, Weight(1)), default, 0);
        Same(At(game, figure, Hand).Translation, place, "and changed");
        var off = Weight(0);
        off.IsOff = true;
        pose.Show(Of(roles, limb, off), default, 0);
        Same(At(game, figure, Hand).Translation, place, "one that is off says nothing");
        var curve = new CurveTrack { Id = "curve", Keys = { TimelineKey.Of(0, 0f) } };
        var follows = new LimbTrack { Id = "weight", Part = LimbPart.Weight, PartOf = "hand", Follows = "curve" };
        pose.Show(Of(roles, limb, follows, curve), default, 0);
        Same(At(game, figure, Hand).Translation, rest, "one may follow a curve");
        pose.Show(Of(roles, limb, follows, new CurveTrack { Id = "curve", Keys = { TimelineKey.Of(0, 1f) } }), default, 0);
        Same(At(game, figure, Hand).Translation, place, "and goes along with a change of that");
    }

    private static void GivesAllBack()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        BoneTransform[] Now() => [.. game.World.ModuleOrAdd<SkeletonPoses>().Of(figure.Id)!.Locals];
        var before = Now();
        using (var pose = new TimelinePose(game.Application, game.World))
        {
            pose.Show(Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, new Vector3(0.3f, 0.7f, 0.3f))), Limb("again", "figure", (0, new Vector3(0.2f, 0.8f, 0.3f)))), default, 0);
            Same(At(game, figure, Hand).Translation, new Vector3(0.2f, 0.8f, 0.3f), "of two that hold one hand the later has the last word");
            pose.PutBack();
            Check(Now().AsSpan().SequenceEqual(before), "a figure is as it was, to the byte, once it is put back");
        }
        var timeline = Of(new() { ["figure"] = figure }, Limb("hand", "figure", (0, new Vector3(0.3f, 0.7f, 0.3f))));
        (timeline.Length, timeline.AtEnd) = (0.5f, TimelineEnd.PutBack);
        var player = game.Play(timeline);
        game.Timelines.Put(player.Id, "figure", figure.Id);
        game.Frames(2);
        Same(At(game, figure, Hand).Translation, new Vector3(0.3f, 0.7f, 0.3f), "a game plays it the same way");
        game.Frames(8);
        Check(Now().AsSpan().SequenceEqual(before), "and gives it back at the end");
    }

    private static void TellsWhatIsWrong()
    {
        using var game = new Game();
        var figure = Figure(game, "figure", Vector3.Zero);
        using var pose = new TimelinePose(game.Application, game.World);
        Dictionary<string, Entity> roles = new() { ["figure"] = figure };
        string Wrong(string of, params TimelineTrack[] tracks)
        {
            pose.Show(Of(roles, tracks), default, 0);
            return pose.Problems.GetValueOrDefault(of, "");
        }
        var limb = Limb("a", "figure", (0, Vector3.Zero));
        limb.Bone = "tail";
        Check(Wrong("a", limb).Contains("tail", StringComparison.Ordinal), "a bone that is not there");
        limb = Limb("a", "figure", (0, Vector3.Zero));
        limb.Bone = "hip";
        Check(Wrong("a", limb).Contains("above", StringComparison.Ordinal), "an end with nothing above it");
        limb = Limb("a", "figure", (0, Vector3.Zero));
        limb.On = "nobody";
        Check(Wrong("a", limb).Contains("nobody", StringComparison.Ordinal), "something to hold on to that is not there");
        Check(Wrong("a", Limb("a", "figure")).Contains("no keys", StringComparison.Ordinal), "a place without a key");
        var lost = new LimbTrack { Id = "w", Part = LimbPart.Weight, PartOf = "x", Keys = { TimelineKey.Of(0, 1f) } };
        Check(Wrong("w", lost).Contains("'x'", StringComparison.Ordinal), "a part of what is not there");
        var empty = new LimbTrack { Id = "w", Part = LimbPart.Weight, PartOf = "a" };
        Check(Wrong("w", Limb("a", "figure", (0, new Vector3(0.3f, 0.7f, 0.3f))), empty).Contains("no keys", StringComparison.Ordinal) && !pose.Problems.ContainsKey("a"), "a part without a key, told of the part alone");
        Same(At(game, figure, Hand).Translation, new Vector3(0.3f, 0.7f, 0.3f), "while the limb is held");
    }
}
