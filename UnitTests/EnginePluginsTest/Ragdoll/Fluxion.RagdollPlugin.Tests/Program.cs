// SPDX-License-Identifier: MIT OR Apache-2.0
// Characters going limp, with no window: a person falling onto a floor without coming apart or through it, its knees
// and elbows folding the way a person's do, its bones where its bodies are, and back to its animation; a creature
// with no rig; one that is turned and half as big; and one destroyed while it lies.
using System.Numerics;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Physics3D;
using Fluxion.Plugins.Ragdoll;

const float FixedStep = 1f / 60;
const int FallSteps = 240;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

var folder = Path.Combine(Path.GetTempPath(), "fluxion-ragdoll-tests");
Directory.CreateDirectory(folder);
using var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = ["Physics3D", "Animation", "Ragdoll"], FixedFrameSeconds = FixedStep,
});

GameWorld Fresh()
{
    application.SetState(new Empty());
    var world = application.State!.World;
    world.Spawn(Transform3D.At(0, -0.5f, 0), Collider3D.Box(new Vector3(20, 0.5f, 20)));
    return world;
}

void Steps(GameWorld world, int count)
{
    for (var step = 0; step < count; step++) world.Step();
}

// A person of 1.7 m in a T-pose facing +Z.
(string Name, HumanBone Bone, string Parent, Vector3 Place)[] person =
[
    ("Hips", HumanBone.Hips, "", new(0, 0.95f, 0)), ("Spine", HumanBone.Spine, "Hips", new(0, 1.05f, 0)), ("Chest", HumanBone.Chest, "Spine", new(0, 1.2f, 0)),
    ("Neck", HumanBone.Neck, "Chest", new(0, 1.42f, 0)), ("Head", HumanBone.Head, "Neck", new(0, 1.5f, 0)),
    ("LeftShoulder", HumanBone.LeftShoulder, "Chest", new(0.05f, 1.4f, 0)), ("LeftUpperArm", HumanBone.LeftUpperArm, "LeftShoulder", new(0.17f, 1.4f, 0)),
    ("LeftLowerArm", HumanBone.LeftLowerArm, "LeftUpperArm", new(0.43f, 1.4f, 0)), ("LeftHand", HumanBone.LeftHand, "LeftLowerArm", new(0.68f, 1.4f, 0)),
    ("LeftUpperLeg", HumanBone.LeftUpperLeg, "Hips", new(0.1f, 0.9f, 0)), ("LeftLowerLeg", HumanBone.LeftLowerLeg, "LeftUpperLeg", new(0.1f, 0.5f, 0)),
    ("LeftFoot", HumanBone.LeftFoot, "LeftLowerLeg", new(0.1f, 0.09f, 0)), ("LeftToes", HumanBone.LeftToes, "LeftFoot", new(0.1f, 0.02f, 0.13f)),
];
var bones = person.Concat(person.Where(bone => bone.Name.StartsWith("Left")).Select(bone =>
    (bone.Name.Replace("Left", "Right"), HumanBones.MirrorOf(bone.Bone), bone.Parent.Replace("Left", "Right"), HumanBones.Mirrored(bone.Place)))).ToArray();
var made = 0;

// With a turn of its own in every bone where asked, as models from other tools have.
(Entity Root, Entity Body) Person(GameWorld world, Transform3D place, bool turnedBones = false)
{
    Quaternion TurnOf(string name) => turnedBones && name.Length > 0 ? Quaternion.CreateFromYawPitchRoll(name.Length * 0.7f, name[0] * 0.3f, 1.1f) : Quaternion.Identity;
    var parts = new List<Bone>();
    var rig = new HumanoidRig { HipsRest = bones[0].Item4 };
    foreach (var (name, bone, parent, at) in bones)
    {
        var above = Array.FindIndex(bones, other => other.Item1 == parent);
        var from = above < 0 ? BoneTransform.Identity : new BoneTransform(bones[above].Item4, TurnOf(parent), Vector3.One);
        parts.Add(new Bone(name, above) { Rest = new BoneTransform(at, TurnOf(name), Vector3.One).RelativeTo(from) });
        rig.SetBone(bone, new BonePlace("Body", name), new BoneRest(TurnOf(name), TurnOf(parent)));
    }
    var number = made++;
    var root = world.Spawn(place, Avatar3D.Of(application.Resources.Add($"person{number}.rig", rig)), new Ragdoll3D());
    var body = world.Spawn(Transform3D.At(0, 0, 0), Skeleton3D.Of(application.Resources.Add($"person{number}.skeleton", new Skeleton([.. parts]))));
    body.SetParent(root);
    body.Name = "Body";
    return (root, body);
}

SkeletonPose PoseOf(GameWorld world, Entity body) => world.ModuleOrAdd<SkeletonPoses>().Of(body.Id)!;
Vector3 PlaceOf(SkeletonPose pose, string bone) => pose.PlaceOf(pose.Skeleton.Find(bone)).Translation;

foreach (var turnedBones in (bool[])[false, true])
{
    var world = Fresh();
    var kind = turnedBones ? "a person with turned bones" : "a person";
    var (root, body) = Person(world, Transform3D.At(0, 0, 0), turnedBones);
    var ragdolls = world.ModuleOrAdd<Ragdolls3D>();
    Steps(world, 2);
    var pose = PoseOf(world, body);
    var rest = pose.Locals.ToArray();
    Check(ragdolls.BodiesOf(root.Id).Length == 0, $"{kind} has no bodies while it is not limp");
    root.Get<Ragdoll3D>().Value.Active = true;
    root.Get<Ragdoll3D>().Value.Velocity = new Vector3(0, 0, 1.5f);
    var (furthestKnee, furthestElbow, wrongKnee, wrongElbow, pulled) = (0f, 0f, 0f, 0f, 0f);
    for (var step = 0; step < FallSteps; step++)
    {
        world.Step();
        foreach (var side in (string[])["Left", "Right"])
        {
            Vector3 Way(string from, string to) => Vector3.Normalize(PlaceOf(pose, side + to) - PlaceOf(pose, side + from));
            // The upper bone turns from rest as its body does: what was its front at rest says which way the lower folds.
            Vector3 Front(string bone) => Vector3.Transform(Vector3.UnitZ, pose.PlaceOf(pose.Skeleton.Find(side + bone)).Rotation * Quaternion.Conjugate(TurnAtRest(pose, side + bone)));
            var knee = Vector3.Dot(Way("LowerLeg", "Foot"), Front("UpperLeg"));
            var elbow = Vector3.Dot(Way("LowerArm", "Hand"), Front("UpperArm"));
            (furthestKnee, wrongKnee) = (MathF.Min(furthestKnee, knee), MathF.Max(wrongKnee, knee));
            (furthestElbow, wrongElbow) = (MathF.Max(furthestElbow, elbow), MathF.Min(wrongElbow, elbow));
        }
        foreach (var one in ragdolls.BodiesOf(root.Id))
            if (one.TryGet<Joint3D>(out var joint) && world.EntityOf(joint.Value.Connected) is { IsAlive: true } above)
                pulled = MathF.Max(pulled, Vector3.Distance(one.Get<Transform3D>().Value.Position, Applied(above.Get<Transform3D>().Value, joint.Value.ConnectedPosition)));
    }
    Check(ragdolls.BodiesOf(root.Id).Length == 16, $"{kind} is 16 bodies: {ragdolls.BodiesOf(root.Id).Length}");
    var head = PlaceOf(pose, "Head");
    Check(head.Y is > 0 and < 0.5f, $"{kind} lies on the floor: its head at {head}");
    foreach (var bone in bones) Check(PlaceOf(pose, bone.Item1).Y > -0.05f, $"{kind}'s {bone.Item1} is not through the floor: {PlaceOf(pose, bone.Item1)}");
    Check(pulled < 0.05f, $"{kind} does not come apart: {pulled * 100:F1} cm at the most");
    Check(furthestKnee < -0.3f && wrongKnee < 0.2f, $"{kind}'s knees fold to the back alone: {furthestKnee:F2} to {wrongKnee:F2}");
    Check(furthestElbow > 0.1f && wrongElbow > -0.2f, $"{kind}'s elbows fold to the front alone: {wrongElbow:F2} to {furthestElbow:F2}");
    var hips = ragdolls.BodyOf(root.Id, "Hips");
    Check(hips.IsAlive && Vector3.Distance(hips.Get<Transform3D>().Value.Position, PlaceOf(pose, "Hips")) < 0.02f, $"{kind}'s hips are where their body is");
    Check(MathF.Abs(Vector3.Distance(PlaceOf(pose, "LeftUpperLeg"), PlaceOf(pose, "LeftLowerLeg")) - 0.4f) < 1e-3f, $"{kind}'s bones keep their length");

    root.Get<Ragdoll3D>().Value.Active = false;
    Steps(world, 2);
    Check(!hips.IsAlive && ragdolls.BodiesOf(root.Id).Length == 0, $"{kind}'s bodies are gone once it is not limp");
    Check(PlaceOf(pose, "Head").Y < 0.7f, $"{kind} is not back at once");
    Steps(world, 30);
    for (var bone = 0; bone < rest.Length; bone++)
        Check(Vector3.Distance(pose.Locals[bone].Translation, rest[bone].Translation) < 1e-4f && MathF.Abs(Quaternion.Dot(pose.Locals[bone].Rotation, rest[bone].Rotation)) > 0.9999f,
              $"{kind}'s {pose.Skeleton.Bones[bone].Name} is back where it was");
    // Moved by a script now, it is left alone.
    pose.Locals[0].Translation += Vector3.UnitX;
    pose.Moved();
    Steps(world, 2);
    Check(MathF.Abs(pose.Locals[0].Translation.X - rest[0].Translation.X - 1) < 1e-4f, $"{kind} that is back is the animation's again");
}

{
    // Turned a quarter and half as big: the bodies are in the world, the bones in the skeleton.
    var world = Fresh();
    var place = Transform3D.At(3, 0, 2) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2), Scale = new Vector3(0.5f) };
    var (root, body) = Person(world, place);
    root.Get<Ragdoll3D>().Value.Active = true;
    world.Step();
    var pose = PoseOf(world, body);
    var ragdolls = world.ModuleOrAdd<Ragdolls3D>();
    var hand = ragdolls.BodyOf(root.Id, "LeftHand").Get<Transform3D>().Value.Position;
    // Its left, at +X, is at -Z once turned.
    Check(Vector3.Distance(hand, new Vector3(3, 0.7f, 2 - 0.34f)) < 0.03f, $"a small person's hand is where it is drawn: {hand}");
    Steps(world, FallSteps);
    var head = Applied(place, PlaceOf(pose, "Head"));
    Check(head.Y is > 0 and < 0.3f && Vector3.Distance(head, ragdolls.BodyOf(root.Id, "Head").Get<Transform3D>().Value.Position) < 0.05f, $"and it falls: its head at {head}");
    var before = world.ModuleOrAdd<PhysicsWorld3D>().BodyCount;
    root.Despawn();
    Steps(world, 2);
    Check(world.ModuleOrAdd<PhysicsWorld3D>().BodyCount == before - 16, "one destroyed takes its bodies with it");
}

{
    // Saved while it is limp, its bodies are not in the scene; and one that has them from an older scene is given its own in their place.
    var world = Fresh();
    var physics = world.ModuleOrAdd<PhysicsWorld3D>();
    var (root, _) = Person(world, Transform3D.At(0, 0, 0));
    var (other, _) = Person(world, Transform3D.At(4, 0, 0));
    foreach (var whose in (Entity[])[root, other]) world.Spawn(Transform3D.At(0, 5, 0), new RigidBody3D(), Collider3D.Sphere(0.1f), new PhysicalBone3D { Character = whose.Id });
    world.Step();
    var before = physics.BodyCount;
    root.Get<Ragdoll3D>().Value.Active = true;
    Steps(world, 2);
    Check(world.ModuleOrAdd<Ragdolls3D>().BodiesOf(root.Id).Length == 16 && physics.BodyCount == before - 1 + 16, $"the bodies of an older scene make way: {physics.BodyCount} after {before}");
    var saved = System.Text.Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources, Indent = 0 }));
    // The floor, two people of two entities, and the body that nothing has made way for.
    Check(System.Text.Json.JsonDocument.Parse(saved).RootElement.GetProperty("entities").GetArrayLength() == 6 && saved.Contains("\"active\":true"), $"no body of a limp character is saved: {saved}");
}

{
    // A snake of eight bones, with no rig.
    var world = Fresh();
    var snake = world.Spawn(Transform3D.At(0, 1, 0), new Ragdoll3D { Active = true }, Skeleton3D.Of(application.Resources.Add("snake.skeleton",
        new Skeleton([.. Enumerable.Range(0, 8).Select(bone => new Bone($"Bone{bone}", bone - 1) { Rest = BoneTransform.At(new Vector3(bone == 0 ? 0 : 0.2f, 0, 0)) })]))));
    Steps(world, FallSteps);
    var pose = PoseOf(world, snake);
    Check(world.ModuleOrAdd<Ragdolls3D>().BodiesOf(snake.Id).Length == 7, "a creature's body for every bone but its tip");
    for (var bone = 0; bone < 8; bone++) Check(PlaceOf(pose, $"Bone{bone}").Y is > -1.02f and < -0.7f, $"it lies on the floor: {PlaceOf(pose, $"Bone{bone}")}");

    var allocated = GC.GetAllocatedBytesForCurrentThread();
    Steps(world, 60);
    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
    Check(allocated == 0, $"a second of a limp creature takes no memory: {allocated} bytes");
}

{
    // Two snakes of one skeleton: one says nothing and swings as such do, the other says how far and how thick.
    var world = Fresh();
    var skeleton = application.Resources.Add("two snakes.skeleton", new Skeleton([.. Enumerable.Range(0, 5).Select(bone =>
        new Bone($"Bone{bone}", bone - 1) { Rest = BoneTransform.At(new Vector3(bone == 0 ? 0 : bone == 4 ? 0.04f : 0.2f, 0, 0)) })]));
    var usual = world.Spawn(Transform3D.At(0, 1, 0), new Ragdoll3D { Active = true }, Skeleton3D.Of(skeleton));
    var stiff = world.Spawn(Transform3D.At(0, 1, 3), new Ragdoll3D { Active = true, Swing = 0.1f, Twist = 0.2f, Thickness = 0.4f, ShortestBone = 0.5f }, Skeleton3D.Of(skeleton));
    world.Step();
    var ragdolls = world.ModuleOrAdd<Ragdolls3D>();
    (Joint3D Joint, float Radius) Second(Entity snake) => (ragdolls.BodiesOf(snake.Id)[1].Get<Joint3D>().Value, ragdolls.BodiesOf(snake.Id)[1].Get<Collider3D>().Value.Radius);
    var (joint, radius) = Second(usual);
    Check(joint.Swing == float.DegreesToRadians(45) && joint.TwistLower == -float.DegreesToRadians(30) && joint.TwistUpper == float.DegreesToRadians(30) && radius == 0.2f * 0.2f,
          $"a creature that says nothing swings by 45 degrees, twists by 30 and is a fifth as thick as long: {joint.Swing}, {joint.TwistUpper}, {radius}");
    (joint, radius) = Second(stiff);
    Check(MathF.Abs(joint.Swing - 0.1f) < 1e-5f && MathF.Abs(joint.TwistUpper - 0.2f) < 1e-5f && MathF.Abs(radius - 0.08f) < 1e-5f, $"one that says them has its own: {joint.Swing}, {joint.TwistUpper}, {radius}");
    Check(ragdolls.BodiesOf(usual.Id).Length == 4 && ragdolls.BodiesOf(stiff.Id).Length == 3, "and a body only for the bones it finds long enough");
}

Console.WriteLine($"Fluxion.RagdollPlugin: {checks} checks passed");
return 0;

static Vector3 Applied(in Transform3D place, Vector3 point) => place.Position + Vector3.Transform(point * place.Scale, place.Rotation);

static Quaternion TurnAtRest(SkeletonPose pose, string bone)
{
    Span<Matrix4x4> globals = stackalloc Matrix4x4[pose.Skeleton.Count];
    pose.Skeleton.RestGlobals(globals);
    return BoneTransform.FromMatrix(globals[pose.Skeleton.Find(bone)]).Rotation;
}

internal sealed class Empty : GameState;
