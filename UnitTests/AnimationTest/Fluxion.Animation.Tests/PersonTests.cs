// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>A person's bones fitted to avatars made other ways, an avatar's look, its expressions and its spring
/// bones' steps, with no world.</summary>
internal static class PersonTests
{
    private const float QuarterTurn = MathF.PI / 2;

    public static void Run()
    {
        TurnedNoughtIsAtRest();
        ATurnCarriesAcrossPeople();
        FacingBackTurnsToItsOwnLeft();
        HipsStandAsHighAsTheAvatar();
        FitsAreTheRigs();
        EyesLookUpThenRound();
        AnglesFromTheEyes();
        EyesTurnFromTheirRest();
        EyeRangeReplacesTheMaps();
        LooksByExpressions();
        ExpressionWeightsAndOverrides();
        SpringTailsStep();
    }

    private static Quaternion About(Vector3 axis, float radians) => Quaternion.CreateFromAxisAngle(axis, radians);

    private static void TurnedNoughtIsAtRest()
    {
        var parentRest = About(Vector3.UnitX, 0.9f);
        var rest = parentRest * About(Vector3.UnitZ, -0.4f);
        var fit = HumanoidFit.Turn(rest, parentRest, Quaternion.Identity);
        SameTurn(Quaternion.Conjugate(parentRest) * rest, fit.Onto(Quaternion.Identity), "nought turned is its rest");
        SameTurn(Quaternion.Identity, HumanoidFit.TurnFromFile(parentRest, rest, Quaternion.Identity, Quaternion.Conjugate(parentRest) * rest),
                 "a file's bone at rest is turned nought");
    }

    private static void ATurnCarriesAcrossPeople()
    {
        var fileParent = About(Vector3.UnitY, 0.5f);
        var fileRest = fileParent * About(Vector3.UnitX, 1.2f);
        var avatarParent = About(Vector3.UnitZ, -0.7f);
        var avatarRest = avatarParent * About(Vector3.UnitY, 2.0f);
        var local = Quaternion.Conjugate(fileParent) * fileRest * About(Vector3.UnitX, 0.3f);
        var person = HumanoidFit.TurnFromFile(fileParent, fileRest, Quaternion.Identity, local);
        var put = HumanoidFit.Turn(avatarRest, avatarParent, Quaternion.Identity).Onto(person);
        SameTurn(fileParent * local * Quaternion.Conjugate(fileRest), avatarParent * put * Quaternion.Conjugate(avatarRest), "each turned the same from its rest");
    }

    private static void FacingBackTurnsToItsOwnLeft()
    {
        var back = About(Vector3.UnitY, MathF.PI);
        var fit = HumanoidFit.Turn(Quaternion.Identity, Quaternion.Identity, back);
        var down = About(Vector3.UnitX, QuarterTurn);
        Near(-Vector3.UnitY, Vector3.Transform(Vector3.UnitZ, down), "a quarter about x tips +Z down");
        Near(-Vector3.UnitY, Vector3.Transform(-Vector3.UnitZ, fit.Onto(down)), "the avatar's forward tipped down too");
        SameTurn(down, HumanoidFit.TurnFromFile(Quaternion.Identity, Quaternion.Identity, back, fit.Onto(down)), "a file facing -Z gives the same turn");
    }

    private static void HipsStandAsHighAsTheAvatar()
    {
        var fileParent = new BoneTransform(new Vector3(0, 0.1f, 0), About(Vector3.UnitY, 0.3f), Vector3.One);
        var fileRest = new Vector3(0, 0.8f, 0);
        var local = fileParent.ApplyInverse(new Vector3(0.4f, 0.4f, 0));
        var person = HumanoidFit.PlaceFromFile(fileParent, fileRest, Quaternion.Identity, local);
        Near(new Vector3(0.5f, 0.5f, 0), person, "a file's hips over their height");
        var place = HumanoidFit.Place(new BoneTransform(Vector3.Zero, Quaternion.Identity, new Vector3(0.01f)), new Vector3(0, 1.6f, 0), Quaternion.Identity);
        Near(new Vector3(80, 80, 0), place.Onto(person), "put as high as the avatar stands, under an armature scaled down", 1e-3f);
        Near(new Vector3(0, 160, 0), place.Onto(place.RestPlace), "at rest, where its hips are at rest", 1e-3f);
        var back = HumanoidFit.Place(BoneTransform.Identity, new Vector3(0, 1.6f, 0), About(Vector3.UnitY, MathF.PI));
        Near(new Vector3(-0.8f, 0.8f, 0), back.Onto(person), "one facing -Z put to its own left");
    }

    private static void FitsAreTheRigs()
    {
        var rig = new HumanoidRig();
        Check(rig.FitOf(HumanBone.Hips, HumanChannel.Rotation) == null, "no fit for a bone it has not");
        rig.SetBone(HumanBone.Hips, new BonePlace(""));
        rig.SetBone(HumanBone.Spine, new BonePlace(""), new BoneRest(About(Vector3.UnitX, 1), Quaternion.Identity));
        rig.HipsRest = new Vector3(0, 0.9f, 0);
        SameTurn(About(Vector3.UnitX, 1), rig.FitOf(HumanBone.Spine, HumanChannel.Rotation)!.Value.Onto(Quaternion.Identity), "the spine's rest");
        Check(rig.FitOf(HumanBone.Spine, HumanChannel.Position) == null, "only the hips have a place");
        var hips = rig.FitOf(HumanBone.Hips, HumanChannel.Position)!.Value;
        Near(new Vector3(0, 0.9f, 0), hips.Onto(hips.RestPlace), "the hips at rest");
        rig.HipsRest = Vector3.Zero;
        Near(new Vector3(0, 0.5f, 0), rig.FitOf(HumanBone.Hips, HumanChannel.Position)!.Value.Onto(new Vector3(0, 0.5f, 0)), "hips at the floor as they are");
    }

    private static void EyesLookUpThenRound()
    {
        var half = MathF.Sqrt(0.5f);
        Near(new Vector3(half, 0, half), Vector3.Transform(Vector3.UnitZ, AvatarWorld.EyeTurn(45, 0)), "45 to the left");
        Near(new Vector3(0, half, half), Vector3.Transform(Vector3.UnitZ, AvatarWorld.EyeTurn(0, 45)), "45 up");
        Near(-Vector3.UnitX, Vector3.Transform(Vector3.UnitZ, AvatarWorld.EyeTurn(-90, 0)), "90 to the right");
        var both = Vector3.Transform(Vector3.UnitZ, AvatarWorld.EyeTurn(90, 30));
        Near(0.5f, both.Y, "up kept as it is turned round", 1e-5f);
        Near(0, both.Z, "all the way round", 1e-5f);
    }

    private static void AnglesFromTheEyes()
    {
        var rig = new HumanoidRig { LookAt = new LookAtMaps { Offset = new Vector3(0, 0.1f, 0) }, HeadRest = About(Vector3.UnitX, QuarterTurn) };
        var head = new BoneTransform(new Vector3(0, 1.5f, 0), rig.HeadRest, Vector3.One);
        var (yaw, pitch) = AvatarWorld.AnglesTo(rig, head, new Vector3(1, 1.6f, 1));
        Near(45, yaw, "yaw to the left");
        Near(0, pitch, "level with the eyes");
        (yaw, pitch) = AvatarWorld.AnglesTo(rig, head, new Vector3(0, 2.6f, 1));
        Near(0, yaw, "straight ahead");
        Near(45, pitch, "up");
        head = head with { Rotation = About(Vector3.UnitY, QuarterTurn) * rig.HeadRest };
        Near(0, AvatarWorld.AnglesTo(rig, head, new Vector3(5, 1.6f, 0)).Yaw, "the head turned left: what is to its left is ahead");
        rig.Facing = About(Vector3.UnitY, MathF.PI);
        head = head with { Rotation = rig.HeadRest };
        Near(45, AvatarWorld.AnglesTo(rig, head, new Vector3(-1, 1.6f, -1)).Yaw, "a 0.x avatar faces -Z: its left is -X");
    }

    private static void EyesTurnFromTheirRest()
    {
        var parent = About(Vector3.UnitX, QuarterTurn);
        var own = About(Vector3.UnitZ, 0.7f);
        var eye = new EyeBone(new BonePlace(""), parent * own, parent);
        var turn = AvatarWorld.EyeTurn(30, 10);
        var local = AvatarWorld.RestTurned(Quaternion.Identity, eye, turn);
        SameTurn(turn, parent * local * Quaternion.Conjugate(eye.Rest), "turned on top of its rest under its head at rest");
        SameTurn(own, AvatarWorld.RestTurned(Quaternion.Identity, eye, Quaternion.Identity), "nothing turned is its rest");
        var back = About(Vector3.UnitY, MathF.PI);
        var turnedBack = parent * AvatarWorld.RestTurned(back, eye, AvatarWorld.EyeTurn(90, 0)) * Quaternion.Conjugate(eye.Rest);
        Near(-Vector3.UnitX, Vector3.Transform(-Vector3.UnitZ, turnedBack), "a 0.x's left is the model's -X");
    }

    private static void EyeRangeReplacesTheMaps()
    {
        var rig = new HumanoidRig { LookAt = new LookAtMaps { HorizontalOuter = new RangeMap(90, 2) } };
        var look = new LookAt3D();
        Check(look.MapsOf(rig).HorizontalOuter.Map(45) == 1, "nought keeps the maps");
        look.EyeRange = 20;
        var maps = look.MapsOf(rig);
        Check(maps.HorizontalOuter.Map(10) == 10 && maps.HorizontalInner.Map(10) == 10, "one to one so far");
        Check(maps.VerticalDown.Map(45) == 20, "no further than its range");
        rig.LookAt = rig.LookAt with { Kind = LookAtKind.Expression };
        Check(look.MapsOf(rig).VerticalUp.Map(10) == 0.5f, "expressions made all the way there");
    }

    private static void LooksByExpressions()
    {
        var weights = new Expressions3D { LookRight = 1 };
        var maps = new LookAtMaps
        {
            Kind = LookAtKind.Expression, HorizontalOuter = new RangeMap(90, 1), VerticalUp = new RangeMap(30, 2), VerticalDown = new RangeMap(90, 1),
        };
        AvatarWorld.LookBy(maps, ref weights, 45, 20);
        Check(weights.LookLeft == 0.5f && weights.LookRight == 0, "left, and not right");
        Check(weights.LookUp == 1 && weights.LookDown == 0, "up no further than all the way");
        AvatarWorld.LookBy(maps, ref weights, -90, -45);
        Check(weights.LookLeft == 0 && weights.LookRight == 1, "right");
        Check(weights.LookUp == 0 && weights.LookDown == 0.5f, "down");
    }

    private static ExpressionSet TestSet() => new([
        new Expression("happy") { Preset = ExpressionPreset.Happy, OverrideBlink = ExpressionOverride.Block, OverrideMouth = ExpressionOverride.Blend },
        new Expression("aa") { Preset = ExpressionPreset.Aa },
        new Expression("blink") { Preset = ExpressionPreset.Blink, Binary = true },
        new Expression("Wink"),
    ]);

    private static void ExpressionWeightsAndOverrides()
    {
        var set = TestSet();
        var weights = new Expressions3D();
        weights.WeightOf(set, 0) = 0.25f;
        weights.WeightOf(set, 3) = 0.75f;
        Check(weights.Happy == 0.25f && weights.Custom[0] == 0.75f, "a preset's field, or its place among the avatar's own");
        Check(set.Find("blink") == 2 && set.Find("Wink") == 3 && set.Find("wink") == -1, "found by name");
        Check(set.FieldPath(0) == "happy" && set.FieldPath(3) == "custom[0]", "the field a track names");
        Span<float> made = stackalloc float[4];
        weights = new Expressions3D { Aa = 0.5f, Blink = 0.6f };
        weights.Custom[0] = 2;
        set.MadeOf(weights, made);
        Check(made is [0, 0.5f, 1, 1], "each as its weight, the binary at one");
        weights.Blink = 0.5f;
        set.MadeOf(weights, made);
        Check(made[2] == 0, "a binary one at a half is not made");
        weights = new Expressions3D { Happy = 0.25f, Aa = 1, Blink = 1 };
        set.MadeOf(weights, made);
        Check(made is [0.25f, 0.75f, 0, 0], "a little happy blocks the blink and takes the mouth down by as much");
    }

    private static void SpringTailsStep()
    {
        var hanging = new SpringJoint(new BonePlace(""), -Vector3.UnitY);
        var still = new SpringStep(Vector3.Zero, -Vector3.UnitY, -Vector3.UnitY, -Vector3.UnitY, hanging, 0, Vector3.Zero, AvatarWorld.StepSeconds);
        Near(-Vector3.UnitY, AvatarWorld.Stepped(still, [], []), "a tail at rest with nothing on it stays");

        var carried = still with { Before = new Vector3(-0.1f, -1, 0), Joint = hanging with { Stiffness = 0, Drag = 0 } };
        var next = AvatarWorld.Stepped(carried, [], []);
        Near(1, next.Length(), "kept at its length", 1e-5f);
        Check(next.X > 0.09f, "carried on as it moved");
        Near(-Vector3.UnitY, AvatarWorld.Stepped(carried with { Joint = carried.Joint with { Drag = 1 } }, [], []), "all its drag: it stays");

        var forward = new SpringJoint(new BonePlace(""), Vector3.UnitZ) { Stiffness = 0, GravityPower = 6 };
        var pulled = new SpringStep(Vector3.Zero, Vector3.UnitZ, Vector3.UnitZ, Vector3.UnitZ, forward, 0, Vector3.Zero, AvatarWorld.StepSeconds);
        Check(AvatarWorld.Stepped(pulled, [], []).Y < -0.05f, "gravity pulls it down");
        pulled = pulled with { Joint = forward with { GravityPower = 0 }, Wind = new Vector3(6, 0, 0) };
        Check(AvatarWorld.Stepped(pulled, [], []).X > 0.05f, "the wind pushes it");
        var aside = Vector3.Normalize(new Vector3(1, 0, 1));
        pulled = pulled with { Wind = Vector3.Zero, Now = aside, Before = aside, Joint = forward with { GravityPower = 0, Stiffness = 30 } };
        Check(AvatarWorld.Stepped(pulled, [], []).X < aside.X - 0.1f, "its stiffness brings it back");

        var hit = still with { HitRadius = 0.1f };
        var ball = new PlacedCollider(new Vector3(0.2f, -1, 0), new Vector3(0.2f, -1, 0), 0.2f);
        var pushed = AvatarWorld.Stepped(hit, [0], [ball]);
        Near(1, pushed.Length(), "out of a ball, still at its length", 1e-4f);
        Check(Vector3.Distance(pushed, ball.Start) > 0.29f && pushed.X < 0, "out to the ball's edge and its own");
        var capsule = new PlacedCollider(new Vector3(0.15f, -2, 0), new Vector3(0.15f, 0, 0), 0.1f);
        Check(AvatarWorld.Stepped(hit, [1], [ball, capsule]).X < -0.04f, "out from a capsule's middle");
        Near(-Vector3.UnitY, AvatarWorld.Stepped(hit, [], [ball, capsule]), "one it does not name leaves it be");
    }
}
