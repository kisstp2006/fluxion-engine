// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Assets;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Plugins.Import;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>One animator controller of a person's clips driving characters of different files: an FBX one whose
/// <c>.import</c> names its person's bones, and the avatar <c>FLUXION_TEST_VRM</c> names, where the machine has one;
/// and a 2D sprite character driven by the same kind of controller. Each idles, walks and runs in a blend tree, crouches,
/// jumps and waves with an upper-body layer.</summary>
internal static class AnimatorCharacterTests
{
    private const string AvatarVariable = "FLUXION_TEST_VRM";
    private const string PersonUid = "uid://7c41d2a8-3e95-4f0b-a6d1-2b8e9c4f5a17";
    private const float Degrees = MathF.PI / 180;
    private const float Within = 0.5f;

    public static void Run()
    {
        DrivesAnFbxCharacter();
        DrivesTheAvatar();
        DrivesASpriteCharacter();
    }

    /// <summary>A person's clips, as any avatar plays them: each bone's turn from its rest in a person's space.</summary>
    private const string CharacterClipsText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "idle", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "spine", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] },
            { "target": "", "humanoid": "leftUpperLeg", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } } ] } ] },
          { "name": "walk", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "spine", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.08715574, "y": 0, "z": 0, "w": 0.9961947 } } ] },
            { "target": "", "humanoid": "leftUpperLeg", "property": "rotation", "keys": [ { "time": 0, "value": { "x": -0.17364818, "y": 0, "z": 0, "w": 0.98480775 } } ] } ] },
          { "name": "run", "length": 0.5, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "spine", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.17364818, "y": 0, "z": 0, "w": 0.98480775 } } ] },
            { "target": "", "humanoid": "leftUpperLeg", "property": "rotation", "keys": [ { "time": 0, "value": { "x": -0.34202015, "y": 0, "z": 0, "w": 0.9396926 } } ] } ] },
          { "name": "crouch", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "spine", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0.25881905, "y": 0, "z": 0, "w": 0.9659258 } } ] } ] },
          { "name": "jump", "length": 0.5, "tracks": [
            { "target": "", "humanoid": "hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": -0.13052619, "y": 0, "z": 0, "w": 0.9914449 } } ] } ] },
          { "name": "wave", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "humanoid": "chest", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.13052619, "w": 0.9914449 } } ] },
            { "target": "", "humanoid": "spine", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.38268343, "w": 0.9238795 } } ] },
            { "target": "", "humanoid": "leftUpperArm", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.5, "w": 0.8660254 } } ] } ] } ] }
        """;

    /// <summary>The character's controller: idle, walk and run by speed; crouch while asked; jump from anywhere; and
    /// an upper-body layer that waves, its spine not its own.</summary>
    private const string CharacterText = """
        { "fluxion_animator": 1, "name": "Character", "libraries": [ "character.anim" ],
          "parameters": [ { "name": "speed", "type": "float" }, { "name": "jump", "type": "trigger" }, { "name": "crouch", "type": "bool" } ],
          "masks": [ { "name": "upper", "humanoid": [ "chest", "leftUpperArm", "rightUpperArm", "head" ] } ],
          "layers": [
            { "name": "Base", "machine": { "default": "Locomotion",
              "states": [
                { "name": "Locomotion", "motion": { "tree": "1d", "parameter": "speed",
                    "children": [ { "clip": "idle", "at": 0 }, { "clip": "walk", "at": 1 }, { "clip": "run", "at": 2 } ] },
                  "transitions": [ { "to": "Crouch", "conditions": [ { "parameter": "crouch", "mode": "if" } ], "duration": 0.25 } ] },
                { "name": "Crouch", "motion": "crouch",
                  "transitions": [ { "to": "Locomotion", "conditions": [ { "parameter": "crouch", "mode": "if_not" } ], "duration": 0.25 } ] },
                { "name": "Jump", "motion": "jump", "transitions": [ { "to": "Locomotion", "exit_time": 1, "duration": 0 } ] } ],
              "any": [ { "to": "Jump", "conditions": [ { "parameter": "jump", "mode": "if" } ], "duration": 0, "can_transition_to_self": false } ] } },
            { "name": "Upper", "weight": 0, "mask": "upper", "machine": { "default": "Wave", "states": [ { "name": "Wave", "motion": "wave" } ] } } ] }
        """;

    private static readonly AnimatorFloat Speed = new(0);
    private static readonly AnimatorTrigger Jump = new(1);
    private static readonly AnimatorBool Crouch = new(2);
    private static readonly AnimatorLayer Upper = new(1);

    /// <summary>A character spawned from a model, its person's bones measured by how far each is turned from its rest.</summary>
    private sealed record Character(GameWorld World, Entity Root, HumanoidRig Rig)
    {
        public Component<Animator> Animator => Root.Get<Animator>();

        public bool Has(HumanBone bone) => Rig.PlaceOf(bone) is not null;

        /// <summary>How far, in degrees, the bone is turned from its rest, what it hangs from left out.</summary>
        public float Turned(HumanBone bone)
        {
            var place = Rig.PlaceOf(bone)!.Value;
            var pose = World.ModuleOrAdd<SkeletonPoses>().Of(Root.FindPath(place.Path).Id)!;
            var index = pose.Skeleton.Find(place.Bone);
            var turn = Quaternion.Normalize(pose.Locals[index].Rotation) * Quaternion.Conjugate(Quaternion.Normalize(pose.Skeleton.Bones[index].Rest.Rotation));
            return 2 * MathF.Acos(Math.Clamp(MathF.Abs(turn.W), 0, 1)) / Degrees;
        }
    }

    private static Handle<AnimatorController> AddController(Core.Application.GameApplication application)
    {
        application.Resources.Add("character.anim", AnimationFile.Read(CharacterClipsText, "character.anim"));
        return application.Resources.Add("character.animator", AnimatorFile.Read(CharacterText, "character.animator"));
    }

    /// <summary>What every character of the controller does, whatever its file: idle, a blend of walk and run by speed,
    /// the upper body's wave over it, crouching while asked, a jump and back.</summary>
    private static void PlaysTheController(Character it, string what)
    {
        it.World.Step();
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Locomotion")), $"{what}: it starts in Locomotion");
        Near(0, it.Turned(HumanBone.Spine), $"{what}: idle, its spine at rest", Within);

        it.Animator.SetFloat(Speed, 1.5f);
        it.World.Step();
        Near(15, it.Turned(HumanBone.Spine), $"{what}: half way from walk to run, the spine half way from ten to twenty degrees", Within);
        if (it.Has(HumanBone.LeftUpperLeg)) Near(30, it.Turned(HumanBone.LeftUpperLeg), $"{what}: and the leg", Within);
        var walking = it.Animator.CurrentState();
        Check(walking.Length > 0.5f && walking.Length < 1, $"{what}: a cycle between the walk's second and the run's half: {walking.Length}");

        it.Animator.SetLayerWeight(Upper, 1);
        it.World.Step();
        Near(15, it.Turned(HumanBone.Chest), $"{what}: the upper body waves", Within);
        Near(15, it.Turned(HumanBone.Spine), $"{what}: its spine left to the legs, outside the mask", Within);
        if (it.Has(HumanBone.LeftUpperArm)) Near(60, it.Turned(HumanBone.LeftUpperArm), $"{what}: the arm up", Within);
        it.Animator.SetLayerWeight(Upper, 0.5f);
        it.World.Step();
        Near(7.5f, it.Turned(HumanBone.Chest), $"{what}: half weighed, half waved", Within);
        it.Animator.SetLayerWeight(Upper, 0);

        it.Animator.SetBool(Crouch, true);
        it.World.Step();
        Check(it.Animator.IsInTransition() && it.Animator.NextState().IsName("Crouch"), $"{what}: crouching down");
        it.World.Step();
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Crouch")), $"{what}: crouched");
        Near(30, it.Turned(HumanBone.Spine), $"{what}: bent over", Within);

        it.Animator.SetTrigger(Jump);
        it.World.Step();
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Jump")), $"{what}: jumping from anywhere");
        Near(15, it.Turned(HumanBone.Hips), $"{what}: the hips thrown back", Within);
        Apps.Steps(it.World, 2);
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Locomotion")), $"{what}: landed, a transition a step");
        Apps.Steps(it.World, 2);
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Crouch")), $"{what}: and, still asked to, crouching again");
        it.Animator.SetBool(Crouch, false);
        Apps.Steps(it.World, 2);
        Check(it.Animator.IsInState(AnimatorState.Of("Base/Locomotion")), $"{what}: up and running");
        Near(0, it.Turned(HumanBone.Hips), $"{what}: the hips back at rest", Within);

        var person = it.Animator.Entity;
        Check(person.IsInAnimatorState("Base/Locomotion", 0) && person.IsInAnimatorState("Locomotion", 0), $"{what}: a script may leave out the name of the layer, whose number it gives");
        Check(!person.IsInAnimatorState("Crouch", 0) && !person.IsInAnimatorState("Nowhere", 0) && !person.IsInAnimatorState("Locomotion", layer: 9), $"{what}: and is told no for any other");
        person.PlayAnimatorState("Jump", 0);
        it.World.Step();
        Check(person.IsInAnimatorState("Jump", 0), $"{what}: played by that name too");
        person.PlayAnimatorState("Base/Locomotion", 0);
        it.World.Step();
    }

    /// <summary>The FBX of three bones, its <c>.import</c> making them a person's hips, spine and chest.</summary>
    private static void DrivesAnFbxCharacter()
    {
        var models = Path.Combine(Apps.ProjectFolder, "models");
        Directory.CreateDirectory(models);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "animated.fbx"), Path.Combine(models, "person.fbx"), overwrite: true);
        File.WriteAllText(Path.Combine(models, "person.fbx.uid"), PersonUid);
        File.WriteAllText(Path.Combine(models, "person.fbx" + ImportFile.Extension),
            """{ "humanoid_bones": { "hips": "Root", "spine": "Mid", "chest": "Tip" } }""");
        var (application, world) = Apps.QuarterSecondApp();
        var model = application.Resources.Get(application.Resources.Load<ModelResource>(AssetId.Parse(PersonUid)))!;
        Check(model.Rig.Humanoid is { } rig && rig.PlaceOf(HumanBone.Spine)?.Bone == "Mid", "the FBX is a person by what its .import names");
        var root = ModelScenes.Spawn(world, model, "Character");
        root.Add(Animator.Of(AddController(application)));
        PlaysTheController(new Character(world, root, model.Rig.Humanoid!), "the FBX");
    }

    private static void DrivesTheAvatar()
    {
        var file = Environment.GetEnvironmentVariable(AvatarVariable);
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
        {
            Console.WriteLine($"animation: {AvatarVariable} names no avatar here: the animator's checks of it are left out");
            return;
        }
        var (application, world) = Apps.QuarterSecondApp();
        var model = ModelImporter.Import(File.ReadAllBytes(file), source: "avatar.vrm");
        model.Rig.AddTo(application.Resources, "res://avatar.vrm", model);
        var root = ModelScenes.Spawn(world, model, "Avatar");
        root.Add(Animator.Of(AddController(application)));
        PlaysTheController(new Character(world, root, model.Rig.Humanoid!), "the avatar");
    }

    private const short Walk = 0, Swing = 2, Still = 3;

    /// <summary>A property has no rest to go back to: what stands on the ground keys it there, as a jump that is left
    /// part way would leave it in the air.</summary>
    private const string SpriteClipsText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "stand", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "AnimatedSprite2D.animation", "update": "discrete", "keys": [ { "time": 0, "value": 3 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 } ] } ] },
          { "name": "walk", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "AnimatedSprite2D.animation", "update": "discrete", "keys": [ { "time": 0, "value": 0 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 } ] } ] },
          { "name": "jump", "length": 1, "tracks": [
            { "target": "", "property": "AnimatedSprite2D.animation", "update": "discrete", "keys": [ { "time": 0, "value": 2 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": -10, "ease": "quad_out" }, { "time": 1, "value": 0 } ] } ] } ] }
        """;

    private const string SpriteText = """
        { "fluxion_animator": 1, "name": "Hero", "libraries": [ "hero.anim" ],
          "parameters": [ { "name": "speed", "type": "float" }, { "name": "jump", "type": "trigger" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Stand",
            "states": [
              { "name": "Stand", "motion": "stand", "transitions": [ { "to": "Walk", "conditions": [ { "parameter": "speed", "mode": "greater", "value": 0.1 } ], "duration": 0 } ] },
              { "name": "Walk", "motion": "walk", "transitions": [ { "to": "Stand", "conditions": [ { "parameter": "speed", "mode": "less", "value": 0.1 } ], "duration": 0 } ] },
              { "name": "Jump", "motion": "jump", "transitions": [ { "to": "Walk", "exit_time": 1, "duration": 0 } ] } ],
            "any": [ { "to": "Jump", "conditions": [ { "parameter": "jump", "mode": "if" } ], "duration": 0, "can_transition_to_self": false } ] } } ] }
        """;

    /// <summary>A sprite character the same kind of controller drives: its frames switched by the state it is in, and
    /// moved up and down by its jump.</summary>
    private static void DrivesASpriteCharacter()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var graphics = application.Plugins.Service<Graphics2D>();
        var sheet = graphics.Textures.FromPixels(16, 4, Enumerable.Repeat((byte)255, 16 * 4 * 4).ToArray());
        var frames = graphics.SpriteFrames.AddGrid("hero.frames", sheet, 4, 1,
            new GridAnimation("walk", [0, 1, 2, 3], 4), new GridAnimation("once", [0, 1, 2], 4, AnimationLoop.None),
            new GridAnimation("swing", [0, 1, 2], 4, AnimationLoop.PingPong), new GridAnimation("still", [0], 4));
        application.Resources.Add("hero.anim", AnimationFile.Read(SpriteClipsText, "hero.anim"));
        var controller = application.Resources.Add("hero.animator", AnimatorFile.Read(SpriteText, "hero.animator"));
        var hero = world.Spawn(Transform2D.At(0, 0), new Sprite2D(), AnimatedSprite2D.Autoplaying(frames, Still), Animator.Of(controller));
        ref AnimatedSprite2D Shown() => ref hero.Get<AnimatedSprite2D>().Value;
        world.Step();
        Check(Shown().Animation == Still, "standing, its still frames");
        hero.Get<Animator>().SetFloat(new AnimatorFloat(0), 1);
        world.Step();
        Check(Shown().Animation == Walk && Shown().Playing, "walking, its walk");
        Apps.Steps(world, 2);
        Check(Shown().Frame >= 1, $"its frames going round: {Shown().Frame}");
        hero.Get<Animator>().SetTrigger(new AnimatorTrigger(1));
        world.Step();
        Check(Shown().Animation == Swing, "jumping, its swing");
        Near(0, hero.Get<Transform2D>().Value.Y, "taken off as the step ends");
        world.Step();
        Near(-7.5f, hero.Get<Transform2D>().Value.Y, "up a quarter of a second in, along quad_out");
        Apps.Steps(world, 3);
        Check(Shown().Animation == Walk && hero.Get<Animator>().IsInState(AnimatorState.Of("Base/Walk")), "landed, walking again");
        Near(0, hero.Get<Transform2D>().Value.Y, "on the ground");
    }
}
