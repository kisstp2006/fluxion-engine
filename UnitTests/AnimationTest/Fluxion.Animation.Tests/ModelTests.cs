// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Assets;
using Fluxion.Core.World;
using Fluxion.Plugins.Import;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Imported models playing clips: an FBX character its own, loaded by its id, and the avatar
/// <c>FLUXION_TEST_VRM</c> names, where the machine has one, clips keyed by hand and a <c>.vrma</c>'s.</summary>
internal static class ModelTests
{
    private const string AvatarVariable = "FLUXION_TEST_VRM";
    private const string FbxUid = "uid://2f3a1c9e-6b4d-4e8a-b1c7-5d9e0f1a2b3c";
    private const float Degrees = MathF.PI / 180;
    private const float RestTolerance = 2e-3f;
    private const int SettlingFrames = 100;

    public static void Run()
    {
        FbxCharacterPlaysItsClips();
        AvatarPlaysPersonsClips();
    }

    /// <summary>Every bone of every skeleton at rest is where its node is in the model; with
    /// <paramref name="bindsAtRest"/>, every skin's inverse bind also undoes it, as a glTF's and a VRM's do.</summary>
    private static void BonesAtRest(GameWorld world, ModelResource model, Entity root, string what, bool bindsAtRest)
    {
        var poses = world.ModuleOrAdd<SkeletonPoses>();
        var rig = model.Rig;
        var nodes = rig.Nodes;
        var worstPlace = 0f;
        var worstBind = 0f;
        foreach (var skeleton in rig.Skeletons)
        {
            var entity = skeleton.Node >= 0 ? root.FindPath(nodes.Paths[skeleton.Node]) : root;
            var pose = poses.Of(entity.Id)!;
            var placed = skeleton.Node >= 0 ? nodes.Rests[skeleton.Node] : BoneTransform.Identity;
            for (var bone = 0; bone < pose.Skeleton.Count; bone++)
            {
                var node = Enumerable.Range(0, nodes.Count).First(at => nodes.IsBone(at) && nodes.SkeletonNodeOf(at) == skeleton.Node && nodes.Names[at] == pose.Skeleton.Bones[bone].Name);
                var inModel = BoneTransform.FromMatrix(pose.Globals[bone]).In(placed);
                var size = MathF.Max(1, nodes.Rests[node].Translation.Length());
                worstPlace = MathF.Max(worstPlace, Vector3.Distance(inModel.Translation, nodes.Rests[node].Translation) / size
                                                   + (1 - MathF.Abs(Quaternion.Dot(inModel.Rotation, nodes.Rests[node].Rotation))));
                var bent = pose.Skeleton.Bones[bone].InverseBind * pose.Globals[bone] * placed.ToMatrix();
                worstBind = MathF.Max(worstBind, Apart(bent.M11, 1) + Apart(bent.M22, 1) + Apart(bent.M33, 1) + bent.Translation.Length() / size);
            }
        }
        Check(worstPlace < RestTolerance, $"{what}: every bone at rest where its node is, {worstPlace} off");
        if (bindsAtRest) Check(worstBind < RestTolerance, $"{what}: and every skin bends nothing at rest, {worstBind} off");
    }

    private static float Apart(float value, float wanted) => MathF.Abs(value - wanted);

    private static float AngleBetween(Quaternion first, Quaternion second) =>
        2 * MathF.Acos(Math.Clamp(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(first), Quaternion.Normalize(second))), 0, 1)) / Degrees;

    // ---- An FBX character ---------------------------------------------------------------------------------

    private static void FbxCharacterPlaysItsClips()
    {
        var models = Path.Combine(Apps.ProjectFolder, "models");
        Directory.CreateDirectory(models);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "animated.fbx"), Path.Combine(models, "rig.fbx"), overwrite: true);
        File.WriteAllText(Path.Combine(models, "rig.fbx.uid"), FbxUid);
        var (application, world) = Apps.QuarterSecondApp();
        var handle = application.Resources.Load<ModelResource>(AssetId.Parse(FbxUid));
        var model = application.Resources.Get(handle)!;
        var library = application.Resources.Get(application.Resources.Load<AnimationLibrary>(model.AnimationsId));
        // Blender names an FBX's stacks after their armature and their action: Rig|Wave.
        var wave = library?.Clips.FirstOrDefault(clip => clip.Name.EndsWith("|Wave", StringComparison.Ordinal))?.Name ?? "";
        var bend = library?.Clips.FirstOrDefault(clip => clip.Name.EndsWith("|Bend", StringComparison.Ordinal))?.Name ?? "";
        Check(wave.Length > 0 && bend.Length > 0, "its clips load by their id as an animation library");
        Check(model.Rig.Skeletons.Count == 1 && model.Rig.Skeletons[0].Skeleton.Find("Mid") >= 0, "its bones in a skeleton");

        var character = ModelScenes.Spawn(world, model, "Character");
        InSteps(world, model, character);
        var nodes = model.Rig.Nodes;
        var skeletonNode = model.Rig.Skeletons[0].Node;
        var rigEntity = skeletonNode >= 0 ? character.FindPath(nodes.Paths[skeletonNode]) : character;
        world.Step();
        BonesAtRest(world, model, character, "the FBX", bindsAtRest: false);
        var pose = world.ModuleOrAdd<SkeletonPoses>().Of(rigEntity.Id)!;
        var mid = pose.Skeleton.Find("Mid");
        var tip = pose.Skeleton.Find("Tip");
        float Turned(int bone) => AngleBetween(pose.Skeleton.Bones[bone].Rest.Rotation, pose.Locals[bone].Rotation);

        var player = character.Get<AnimationPlayer>();
        player.Play(wave);
        Apps.Steps(world, 2);
        Near(50, Turned(mid), "half a second into Wave: Mid turned out fifty degrees", 0.5f);
        Near(0, Turned(tip), "Tip not", 0.5f);
        var moved = rigEntity.Get<Fluxion.Core.Spatial.Transform3D>().Value.Position;
        Check(Vector3.Distance(moved, nodes.Locals[skeletonNode].Translation) > 0.1f, "and the rig moved along with it");
        Apps.Steps(world, 2);
        Near(0, Turned(mid), "and back at its end", 0.5f);

        player.Play(bend);
        Apps.Steps(world, 2);
        Near(50, Turned(tip), "half a second into Bend: Tip turned out", 0.5f);
        player.Play(wave, 1);
        world.Step();
        Check(Turned(tip) is > 5 and < 45 && Turned(mid) is > 1 and < 49, $"faded a quarter of the way: each between the two, {Turned(mid)} and {Turned(tip)}");
        Apps.Steps(world, 4);
        Check(player.Value.FadeLength == 0, "the fade done");

        var layer = world.Spawn(AnimationPlayer.LayerOf(character.Id, player.Value.Library));
        library!.Masks.Add(new AnimationMask("tip") { Bones = { new MaskBone(nodes.Paths[skeletonNode], "Tip") } });
        library.Touched();
        layer.Get<AnimationPlayer>().SetMask("tip");
        player.Play(wave);
        layer.Get<AnimationPlayer>().Play(bend);
        Apps.Steps(world, 2);
        Near(50, Turned(mid), "with a layer: Mid as the player has it", 0.5f);
        Near(50, Turned(tip), "and Tip as the layer, which masks all but it", 0.5f);
        application.Resources.Release(handle);
    }

    /// <summary>A model made a step a frame ends as the one made at once, and goes when it is no longer wanted.</summary>
    private static void InSteps(GameWorld world, ModelResource model, Entity whole)
    {
        static string Told(Entity entity)
        {
            var told = entity.Name + "(";
            foreach (var child in entity.Children) told += Told(child);
            return told + ")";
        }
        var spawning = ModelScenes.SpawnInSteps(world, model, "Bit by bit");
        var (steps, progress) = (1, 0f);
        for (; !spawning.Continue(TimeSpan.Zero); steps++)
        {
            Check(spawning.Progress >= progress && spawning.Progress < 1, "a model made in steps: how much of it is made only grows");
            progress = spawning.Progress;
        }
        var (made, wanted) = (Told(spawning.Root), Told(whole));
        Check(steps > 2 && spawning.Progress == 1 && made[made.IndexOf('(')..] == wanted[wanted.IndexOf('(')..], $"a model made in {steps} steps is the one made at once");
        spawning.Root.Despawn();
        var left = ModelScenes.SpawnInSteps(world, model, "Unwanted");
        left.Continue(TimeSpan.Zero);
        left.Root.Despawn();
        Check(left.Continue(TimeSpan.Zero) && left.Finished, "one whose root is gone is done with");
    }

    // ---- An avatar ----------------------------------------------------------------------------------------

    private const string PersonText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "arm down", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": -0.5, "w": 0.8660254 } } ] } ] },
          { "name": "arm forward", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": -0.5, "z": 0, "w": 0.8660254 } } ] } ] },
          { "name": "nod", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "head", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.25881905, "y": 0, "z": 0, "w": 0.9659258 } } ] },
            { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] },
            { "target": "", "expression": "blink", "property": "weight", "keys": [ { "time": 0, "value": 1 } ] } ] },
          { "name": "arm down, nodding", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": -0.5, "w": 0.8660254 } } ] },
            { "target": "", "humanoid": "head", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.25881905, "y": 0, "z": 0, "w": 0.9659258 } } ] } ] } ],
          "blend_spaces": [ { "name": "reach", "points": [ { "animation": "arm down", "at": 0 }, { "animation": "arm forward", "at": 1 } ] } ],
          "masks": [ { "name": "head", "humanoid": [ "head" ] } ] }
        """;

    private sealed record Avatar(GameWorld World, ModelResource Model, Entity Root)
    {
        public HumanoidRig Rig => Model.Rig.Humanoid!;

        /// <summary>Where a person's bone is in the model now, and how it is turned.</summary>
        public BoneTransform PlaceOf(HumanBone bone)
        {
            var place = Rig.PlaceOf(bone)!.Value;
            var nodes = Model.Rig.Nodes;
            var entity = Root.FindPath(place.Path);
            var pose = World.ModuleOrAdd<SkeletonPoses>().Of(entity.Id)!;
            var global = BoneTransform.FromMatrix(pose.Globals[pose.Skeleton.Find(place.Bone)]);
            var skeleton = Model.Rig.Skeletons.First(held => held.Node < 0 ? place.Path.Length == 0 : nodes.Paths[held.Node] == place.Path);
            return global.In(skeleton.Node >= 0 ? nodes.Rests[skeleton.Node] : BoneTransform.Identity);
        }

        public BoneTransform RestOf(HumanBone bone)
        {
            var nodes = Model.Rig.Nodes;
            var place = Rig.PlaceOf(bone)!.Value;
            for (var node = 0; node < nodes.Count; node++)
                if (nodes.PlaceOf(node) == (place.Path, place.Bone)) return nodes.Rests[node];
            throw new InvalidOperationException("no node for " + bone);
        }
    }

    private static void AvatarPlaysPersonsClips()
    {
        var file = Environment.GetEnvironmentVariable(AvatarVariable);
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
        {
            Console.WriteLine($"animation: {AvatarVariable} names no avatar here: its checks are left out");
            return;
        }
        var (application, world) = Apps.QuarterSecondApp();
        var model = ModelImporter.Import(File.ReadAllBytes(file), source: "avatar.vrm");
        model.Rig.AddTo(application.Resources, "res://avatar.vrm", model);
        Check(model.Rig.Humanoid is { } rig && rig.PlaceOf(HumanBone.Hips) is not null && rig.PlaceOf(HumanBone.LeftUpperArm) is not null, "the avatar's person");
        var root = ModelScenes.Spawn(world, model, "Avatar");
        var library = AnimationFile.Read(PersonText, "person.anim");
        root.Add(AnimationPlayer.Of(application.Resources.Add("person.anim", library)));
        var it = new Avatar(world, model, root);
        world.Step();
        BonesAtRest(world, model, root, "the avatar", bindsAtRest: true);

        // A person's turn of the arm, as far from its rest in the model as the clip says.
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -60 * Degrees);
        var forward = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -60 * Degrees);
        var facing = it.Rig.Facing;
        Quaternion InModel(Quaternion turn) => facing * turn * Quaternion.Conjugate(facing);
        var player = root.Get<AnimationPlayer>();
        player.Play("arm down");
        world.Step();
        var upper = it.PlaceOf(HumanBone.LeftUpperArm);
        SameTurn(InModel(down) * it.RestOf(HumanBone.LeftUpperArm).Rotation, upper.Rotation, "the upper arm turned down from its rest", 1e-3f);
        var lower = it.PlaceOf(HumanBone.LeftLowerArm);
        var restWay = it.RestOf(HumanBone.LeftLowerArm).Translation - it.RestOf(HumanBone.LeftUpperArm).Translation;
        Near(Vector3.Transform(restWay, InModel(down)), lower.Translation - upper.Translation, "the elbow carried round with it", 2e-3f);
        Check(lower.Translation.Y < upper.Translation.Y - 0.5f * restWay.Length() * MathF.Sin(50 * Degrees), "below the shoulder");
        SameTurn(it.RestOf(HumanBone.Head).Rotation, it.PlaceOf(HumanBone.Head).Rotation, "the head as it was", 1e-3f);

        // A blend space between two of them: half of each.
        player.Value.SetBlend(0.5f);
        player.Play("reach");
        world.Step();
        SameTurn(InModel(Quaternion.Slerp(down, forward, 0.5f)) * it.RestOf(HumanBone.LeftUpperArm).Rotation, it.PlaceOf(HumanBone.LeftUpperArm).Rotation,
                 "half down and half forward", 2e-3f);

        // A layer over it, masked to the head: the head nods, the arm stays as the player has it, the eyes blink.
        player.Play("arm down");
        var layer = world.Spawn(AnimationPlayer.LayerOf(root.Id, player.Value.Library));
        layer.Get<AnimationPlayer>().SetMask("head");
        layer.Get<AnimationPlayer>().Play("nod");
        world.Step();
        SameTurn(InModel(Quaternion.CreateFromAxisAngle(Vector3.UnitX, 30 * Degrees)) * it.RestOf(HumanBone.Head).Rotation, it.PlaceOf(HumanBone.Head).Rotation,
                 "the head nods by the layer", 2e-3f);
        SameTurn(InModel(down) * it.RestOf(HumanBone.LeftUpperArm).Rotation, it.PlaceOf(HumanBone.LeftUpperArm).Rotation, "the arm, outside its mask, by the player",
                 1e-3f);
        layer.Get<AnimationPlayer>().SetMask("");
        world.Step();
        Check(root.Get<Expressions3D>().Value.Blink == 1, "unmasked, the layer blinks the eyes");
        ExpressionsMoveMorphs(it);
        layer.Despawn();

        EyesLook(it);
        SpringsSwing(it);
        VrmaPlays(it, application, down, InModel);
    }

    /// <summary>Its blink drawn by the morphs it binds, as far as each bind says.</summary>
    private static void ExpressionsMoveMorphs(Avatar it)
    {
        var set = it.Model.Rig.Expressions!;
        var blink = set.Find("blink");
        if (blink < 0) return;
        foreach (var bind in set.Expressions[blink].Morphs)
        {
            var weights = it.Root.FindPath(bind.Path).Get<MorphWeights3D>().Value;
            Near(MathF.Min(1, bind.Weight), weights.Weights[bind.Index], $"the blink's morph {bind.Index} of {bind.Path}", 1e-4f);
        }
    }

    /// <summary>Told to look to its left, its left eye turns out as far as its maps say.</summary>
    private static void EyesLook(Avatar it)
    {
        if (it.Rig.LeftEye is null || it.Rig.LookAt.Kind != LookAtKind.Bone) return;
        ref var look = ref it.Root.Get<LookAt3D>().Value;
        look.Mode = LookMode.Angles;
        look.Yaw = 20;
        it.World.Step();
        var turned = AngleBetween(it.RestOf(HumanBone.LeftEye).Rotation, it.PlaceOf(HumanBone.LeftEye).Rotation);
        Near(it.Rig.LookAt.HorizontalOuter.Map(20), turned, "the left eye turned out as its maps say", 0.05f);
        it.Root.Get<LookAt3D>().Value.Mode = LookMode.None;
    }

    /// <summary>Its springs carried with what they move with, which swings them not; swung by its head as it nods;
    /// and held still, settled again where they were.</summary>
    private static void SpringsSwing(Avatar it)
    {
        if (it.Rig.Springs.Count == 0) return;
        var poses = it.World.ModuleOrAdd<SkeletonPoses>();
        var joints = it.Rig.Springs.SelectMany(spring => spring.Joints).Where(joint => joint.Place.Bone.Length > 0).ToArray();
        Quaternion[] Turns()
        {
            var turns = new Quaternion[joints.Length];
            for (var at = 0; at < joints.Length; at++)
            {
                var pose = poses.Of(it.Root.FindPath(joints[at].Place.Path).Id)!;
                turns[at] = pose.Locals[pose.Skeleton.Find(joints[at].Place.Bone)].Rotation;
                Check(float.IsFinite(turns[at].X + turns[at].Y + turns[at].Z + turns[at].W), "a spring's turn is a number");
            }
            return turns;
        }
        float MostFrom(Quaternion[] before)
        {
            var now = Turns();
            var most = 0f;
            for (var at = 0; at < now.Length; at++) most = MathF.Max(most, AngleBetween(before[at], now[at]));
            return most;
        }
        int OffFrom(Quaternion[] before, float degrees)
        {
            var now = Turns();
            return Enumerable.Range(0, now.Length).Count(at => AngleBetween(before[at], now[at]) > degrees);
        }
        // A frame of a quarter of a second swings them four sixtieths at most: a hundred frames are some seconds.
        Apps.Steps(it.World, SettlingFrames);
        var settled = Turns();
        Check(MostFrom(settled) < 1, "standing still, they stay where they settled");
        var carried = it.Rig.Springs.All(spring => spring.Center is not null);
        it.Root.Get<Fluxion.Core.Spatial.Transform3D>().Value.Position += new Vector3(0.5f, 0, 0);
        it.World.Step();
        if (carried) Check(MostFrom(settled) < 1, $"carried half a metre with what they move with, they swing not: {MostFrom(settled)} degrees");
        it.Root.Get<AnimationPlayer>().Play("arm down, nodding", 0);
        it.World.Step();
        Check(MostFrom(settled) > 2, $"the head nodding swings them: {MostFrom(settled)} degrees");
        Apps.Steps(it.World, SettlingFrames);
        // A tail may come to rest on the other side of a collider than it was: nearly all of them settle back.
        var off = OffFrom(settled, 2);
        Check(off <= joints.Length / 10, $"held still, they settle back: {off} of {joints.Length} more than two degrees off, at most {MostFrom(settled)}");
    }

    /// <summary>A <c>.vrma</c> made here, of a person's arm and blink, brought in and played on the avatar.</summary>
    private static void VrmaPlays(Avatar it, Core.Application.GameApplication application, Quaternion down, Func<Quaternion, Quaternion> inModel)
    {
        using var motion = ModelImporter.Import(MotionBytes(down), source: "wave.vrma");
        Check(motion.Model.Motion is not null && motion.Animations is not null, "a .vrma read as a person's motion");
        var clips = AnimationFile.Read(motion.Animations!, "wave.vrma");
        Check(clips.Clips.Count == 1 && clips.Clips[0].HumanoidTrackOf("", "leftUpperArm", "rotation") is not null, "its arm a person's track");
        var player = it.Root.Get<AnimationPlayer>();
        player.Value.Library = application.Resources.Add("wave.vrma#animations", clips);
        player.Play(clips.Clips[0].Name);
        Apps.Steps(it.World, 4);
        SameTurn(inModel(down) * it.RestOf(HumanBone.LeftUpperArm).Rotation, it.PlaceOf(HumanBone.LeftUpperArm).Rotation, "at its end, the arm as it says", 2e-3f);
        Near(1, it.Root.Get<Expressions3D>().Value.Blink, "and the eyes blinked", 1e-3f);
    }

    /// <summary>A <c>.vrma</c>: hips with an upper arm on them turned to <paramref name="down"/> over a second, and a
    /// blink's node moved from nought to one.</summary>
    private static byte[] MotionBytes(Quaternion down)
    {
        float[] numbers = [0, 1, 0, 0, 0, 1, down.X, down.Y, down.Z, down.W, 0, 0, 0, 1, 0, 0];
        var binary = new byte[numbers.Length * sizeof(float)];
        for (var at = 0; at < numbers.Length; at++) BinaryPrimitives.WriteSingleLittleEndian(binary.AsSpan(at * sizeof(float)), numbers[at]);
        var json = """
            {"asset":{"version":"2.0"},"extensionsUsed":["VRMC_vrm_animation"],
             "extensions":{"VRMC_vrm_animation":{"specVersion":"1.0","humanoid":{"humanBones":{"hips":{"node":0},"leftUpperArm":{"node":1}}},
               "expressions":{"preset":{"blink":{"node":2}}}}},
             "scene":0,"scenes":[{"nodes":[0,2]}],
             "nodes":[{"name":"hips","translation":[0,1,0],"children":[1]},{"name":"leftUpperArm","translation":[0.2,0.4,0]},{"name":"blink"}],
             "buffers":[{"byteLength":BINARY_LENGTH}],
             "bufferViews":[{"buffer":0,"byteOffset":0,"byteLength":8},{"buffer":0,"byteOffset":8,"byteLength":32},{"buffer":0,"byteOffset":40,"byteLength":24}],
             "accessors":[{"bufferView":0,"componentType":5126,"count":2,"type":"SCALAR","min":[0],"max":[1]},
                          {"bufferView":1,"componentType":5126,"count":2,"type":"VEC4"},{"bufferView":2,"componentType":5126,"count":2,"type":"VEC3"}],
             "animations":[{"name":"wave","channels":[{"sampler":0,"target":{"node":1,"path":"rotation"}},{"sampler":1,"target":{"node":2,"path":"translation"}}],
               "samplers":[{"input":0,"output":1},{"input":0,"output":2}]}]}
            """;
        return Glb(Encoding.UTF8.GetBytes(json.Replace("BINARY_LENGTH", binary.Length.ToString(System.Globalization.CultureInfo.InvariantCulture))), binary);
    }

    internal static byte[] Glb(byte[] json, byte[] binary)
    {
        const int Header = 12, ChunkHeader = 8, Align = 4;
        var jsonLength = (json.Length + Align - 1) / Align * Align;
        var binaryLength = (binary.Length + Align - 1) / Align * Align;
        var bytes = new byte[Header + ChunkHeader + jsonLength + ChunkHeader + binaryLength];
        var span = bytes.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(span, 0x46546C67);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], 2);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)bytes.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[Header..], (uint)jsonLength);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(Header + 4)..], 0x4E4F534A);
        span.Slice(Header + ChunkHeader, jsonLength).Fill((byte)' ');
        json.CopyTo(span[(Header + ChunkHeader)..]);
        var binaryAt = Header + ChunkHeader + jsonLength;
        BinaryPrimitives.WriteUInt32LittleEndian(span[binaryAt..], (uint)binaryLength);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(binaryAt + 4)..], 0x004E4942);
        binary.CopyTo(span[(binaryAt + ChunkHeader)..]);
        return bytes;
    }
}
