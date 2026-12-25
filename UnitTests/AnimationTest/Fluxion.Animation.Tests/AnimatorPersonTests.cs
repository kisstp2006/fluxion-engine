// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>What the 3D tests' character's velocity is set on, standing in for the 3D physics' character body, which this
/// test does not load.</summary>
[Component(Name = "CharacterBody3D", SnakeCaseFields = true)]
public struct StandInCharacter
{
    public Vector3 Velocity;
}

/// <summary>Animators on a person of a skeleton, a quarter of a second a frame: root motion moved onto the entity or
/// handed to its character, the root's turn, a person's clip mirrored, IK goals reached, and the head turned to look.</summary>
internal static class AnimatorPersonTests
{
    private const int Hips = 0, Head = 2, LeftUpperLeg = 3, LeftLowerLeg = 4, LeftFoot = 5, RightUpperLeg = 6;
    private const float Within = 2e-3f;

    public static void Run()
    {
        RootMotionMovesTheEntity();
        TheRootsTurnTurnsTheEntity();
        TheCharacterTakesTheVelocity();
        MirroredPlaysTheOtherSide();
        GoalsAreReached();
        TheHeadLooks();
    }

    private const string PersonText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "stand", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "hips", "property": "position", "keys": [ { "time": 0, "value": [0, 1, 0] }, { "time": 1, "value": [0, 1, 0] } ] } ] },
          { "name": "stride", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "hips", "property": "position", "keys": [ { "time": 0, "value": [0, 1, 0] }, { "time": 1, "value": [0, 1, 1] } ] },
            { "target": "", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] } ] },
          { "name": "turn", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "hips", "property": "position", "keys": [ { "time": 0, "value": [0, 1, 0] }, { "time": 1, "value": [0, 1, 0] } ] },
            { "target": "", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } },
                                                                               { "time": 1, "value": { "x": 0, "y": 0.70710678, "z": 0, "w": 0.70710678 } } ] } ] },
          { "name": "kick", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "leftUpperLeg", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.25881905, "w": 0.96592583 } } ] } ] } ] }
        """;

    private const string PersonAnimatorText = """
        { "fluxion_animator": 1, "libraries": [ "person.anim" ],
          "parameters": [ { "name": "mirror", "type": "bool" } ],
          "layers": [ { "name": "Base", "ik": true, "machine": { "default": "Stand", "states": [
            { "name": "Stand", "motion": "stand" },
            { "name": "Stride", "motion": "stride" },
            { "name": "Turn", "motion": "turn" },
            { "name": "Kick", "motion": "kick", "mirror_parameter": "mirror" } ] } } ] }
        """;

    private sealed record Person(GameWorld World, Entity Root, Entity Body)
    {
        public Component<Animator> Animator => Root.Get<Animator>();
        public ref Transform3D Placed => ref Root.Get<Transform3D>().Value;
        public SkeletonPose Pose => World.ModuleOrAdd<SkeletonPoses>().Of(Body.Id)!;
        public BoneTransform Local(int bone) => Pose.Locals[bone];
        /// <summary>Where a bone is in its skeleton's space, worked out again.</summary>
        public Matrix4x4 Global(int bone)
        {
            Pose.Update();
            return Pose.Globals[bone];
        }
    }

    /// <summary>A person a metre high at the hips, its legs nine tenths long, facing +Z, its skeleton on a child called
    /// Body.</summary>
    private static Person MakePerson()
    {
        var (application, world) = Apps.QuarterSecondApp();
        Bone At(string name, int parent, float x, float y) => new(name, parent) { Rest = BoneTransform.At(new Vector3(x, y, 0)) };
        var skeleton = application.Resources.Add("person.skeleton", new Skeleton([
            At("Hips", -1, 0, 1), At("Spine", 0, 0, 0.2f), At("Head", 1, 0, 0.4f),
            At("LeftUpperLeg", 0, 0.1f, 0), At("LeftLowerLeg", 3, 0, -0.45f), At("LeftFoot", 4, 0, -0.45f),
            At("RightUpperLeg", 0, -0.1f, 0), At("RightLowerLeg", 6, 0, -0.45f), At("RightFoot", 7, 0, -0.45f)]));
        var rig = new HumanoidRig { HipsRest = new Vector3(0, 1, 0) };
        foreach (var (bone, name) in new[]
                 {
                     (HumanBone.Hips, "Hips"), (HumanBone.Spine, "Spine"), (HumanBone.Head, "Head"),
                     (HumanBone.LeftUpperLeg, "LeftUpperLeg"), (HumanBone.LeftLowerLeg, "LeftLowerLeg"), (HumanBone.LeftFoot, "LeftFoot"),
                     (HumanBone.RightUpperLeg, "RightUpperLeg"), (HumanBone.RightLowerLeg, "RightLowerLeg"), (HumanBone.RightFoot, "RightFoot"),
                 })
            rig.SetBone(bone, new BonePlace("Body", name), BoneRest.Identity);
        var person = application.Resources.Add("person.rig", rig);
        application.Resources.Add("person.anim", AnimationFile.Read(PersonText, "person.anim"));
        var controller = application.Resources.Add("person.animator", AnimatorFile.Read(PersonAnimatorText, "person.animator"));
        var root = world.Spawn(Transform3D.At(0, 0, 0), Avatar3D.Of(person), Animators.Animator.Of(controller));
        var body = world.Spawn(Transform3D.At(0, 0, 0), Skeleton3D.Of(skeleton));
        body.SetParent(root);
        body.Name = "Body";
        return new Person(world, root, body);
    }

    private static void RootMotionMovesTheEntity()
    {
        var it = MakePerson();
        it.Animator.Play(AnimatorState.Of("Base/Stride"));
        it.World.Step();
        Near(new Vector3(0, 1, 0.25f), it.Local(Hips).Translation, "with no root motion, the hips walk off", Within);
        Near(Vector3.Zero, it.Placed.Position, "and the entity stays");
        it.Animator.Value.RootMotion = RootMotionMode.Transform;
        it.World.Step();
        Near(new Vector3(0, 0, 0.25f), it.Placed.Position, "the entity moved as far as the hips went", Within);
        Near(new Vector3(0, 1, 0), it.Local(Hips).Translation, "the hips kept over it", Within);
        Apps.Steps(it.World, 3);
        Near(new Vector3(0, 0, 1), it.Placed.Position, "on round the loop, never back", Within);
        it.Placed.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        it.World.Step();
        Near(new Vector3(0.25f, 0, 1), it.Placed.Position, "the way it faces", Within);
        Near(new Vector3(0, 0, 0.25f), it.Animator.RootDelta, "the step's root motion, in its own space", Within);
    }

    private static void TheRootsTurnTurnsTheEntity()
    {
        var it = MakePerson();
        it.Animator.Value.RootMotion = RootMotionMode.Transform;
        it.Animator.Value.RootRotation = true;
        it.Animator.Play(AnimatorState.Of("Base/Turn"));
        it.World.Step();
        SameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 8), it.Placed.Rotation, "turned an eighth of a half", Within);
        SameTurn(Quaternion.Identity, it.Local(Hips).Rotation, "the hips facing as at rest", Within);
        Apps.Steps(it.World, 3);
        SameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), it.Placed.Rotation, "a quarter round in a second", Within);
    }

    private static void TheCharacterTakesTheVelocity()
    {
        var it = MakePerson();
        it.Root.Add(new StandInCharacter { Velocity = new Vector3(0, -3, 0) });
        it.Animator.Value.RootMotion = RootMotionMode.Character;
        it.Animator.Play(AnimatorState.Of("Base/Stride"));
        it.World.Step();
        Near(new Vector3(0, -3, 1), it.Root.Get<StandInCharacter>().Value.Velocity, "a metre a second across, its fall kept", Within);
        Near(Vector3.Zero, it.Placed.Position, "moved by its character, not the animator");
    }

    private static void MirroredPlaysTheOtherSide()
    {
        var it = MakePerson();
        var kick = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 6);
        it.Animator.Play(AnimatorState.Of("Base/Kick"));
        it.World.Step();
        SameTurn(kick, it.Local(LeftUpperLeg).Rotation, "the left leg kicks", Within);
        SameTurn(Quaternion.Identity, it.Local(RightUpperLeg).Rotation, "the right at rest", Within);
        it.Animator.SetBool(new AnimatorBool(0), true);
        it.World.Step();
        SameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -MathF.PI / 6), it.Local(RightUpperLeg).Rotation, "mirrored, the right kicks the other way", Within);
        SameTurn(Quaternion.Identity, it.Local(LeftUpperLeg).Rotation, "the left back at rest", Within);
        Check(it.Root.Get<Animator>().Value.Controller.IsNone == false && it.Animator.Runtime!.Graph.UsesMirror, "the controller mirrors");
    }

    private static void GoalsAreReached()
    {
        var it = MakePerson();
        var passes = 0;
        it.World.Messages.Connect(it.Root.Id, (Entity _, in Animator.IKPass pass) => passes += pass.Layer == 0 ? 1 : 0);
        it.World.Step();
        Check(passes == 1 && it.Animator.Runtime!.HasIkPass, "told of its IK pass");
        var goal = new Vector3(0.1f, 0.4f, 0.2f);
        it.Animator.SetIKPosition(AvatarGoal.LeftFoot, goal, 1);
        it.World.Step();
        Near(goal, it.Global(LeftFoot).Translation, "the foot on its goal", 1e-3f);
        Check(it.Global(LeftLowerLeg).Translation.Z > 0, "the knee bent forward");
        Near(0.45f, Vector3.Distance(it.Global(LeftUpperLeg).Translation, it.Global(LeftLowerLeg).Translation), "the thigh as long", 1e-3f);
        it.Animator.SetIKPosition(AvatarGoal.LeftFoot, goal, 0.5f);
        it.World.Step();
        Near(Vector3.Lerp(new Vector3(0.1f, 0.1f, 0), goal, 0.5f), it.Global(LeftFoot).Translation, "half way there", 1e-3f);
        it.Animator.SetIKPosition(AvatarGoal.LeftFoot, goal, 0);
        it.World.Step();
        Near(new Vector3(0.1f, 0.1f, 0), it.Global(LeftFoot).Translation, "let go, back at rest", 1e-3f);
        it.Placed.Position = new Vector3(5, 0, 0);
        it.Animator.SetIKPosition(AvatarGoal.LeftFoot, goal + new Vector3(5, 0, 0), 1);
        it.World.Step();
        Near(goal, it.Global(LeftFoot).Translation, "a goal in the world, wherever the person is", 1e-3f);
    }

    private static void TheHeadLooks()
    {
        var it = MakePerson();
        it.Animator.SetLookAt(new Vector3(0, 1.6f, 5), 1);
        it.World.Step();
        var facing = Vector3.TransformNormal(Vector3.UnitZ, it.Global(Head));
        Near(Vector3.UnitZ, facing, "looking ahead, it faces ahead", 1e-3f);
        it.Animator.SetLookAt(new Vector3(5, 1.6f, 0), 1);
        it.World.Step();
        facing = Vector3.TransformNormal(Vector3.UnitZ, it.Global(Head));
        Check(facing.X > 0.95f && facing.Z > 0, $"turned to its left, no farther than it can: {facing}");
        it.Animator.SetLookAt(new Vector3(5, 1.6f, 0), 0.5f);
        it.World.Step();
        facing = Vector3.TransformNormal(Vector3.UnitZ, it.Global(Head));
        Near(MathF.PI * 2 / 9, MathF.Atan2(facing.X, facing.Z), "half way", 1e-3f);
        it.Animator.Value.MaxHeadTurn = MathF.PI / 6;
        it.Animator.SetLookAt(new Vector3(5, 1.6f, 0), 1);
        it.World.Step();
        facing = Vector3.TransformNormal(Vector3.UnitZ, it.Global(Head));
        Near(MathF.PI / 6, MathF.Atan2(facing.X, facing.Z), "one whose head turns less stops there", 1e-3f);
    }
}
