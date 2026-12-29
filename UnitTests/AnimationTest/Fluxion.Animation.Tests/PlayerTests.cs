// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;
using Finished = Fluxion.Animation.Players.AnimationPlayer.AnimationFinished;

namespace Fluxion.Animation.Tests;

/// <summary>Players through a whole application, a quarter of a second a frame.</summary>
internal static class PlayerTests
{
    public static void Run()
    {
        PlaysAndSays();
        PlaysByTheThing();
        LoopsBouncesAndQueues();
        AutoplaysPausesAndSeeks();
        BackwardsPausedAndQueueForgotten();
        ScenesKeepThePlayer();
        EditorsAddAndScrub();
        BonesMoveAndWriteBack();
        MorphsMoveAndWriteBack();
        ChangesFade();
        BlendSpacesPlayInStep();
        LayersMaskAndWeigh();
        AdditiveLayersAndFadesIn();
        PausedLayerWeightPosesAgain();
        BonesAreFoundHoweverDeep();
    }

    private const string LibraryText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "fade", "length": 1, "tracks": [
            { "target": "", "property": "Appearance.modulate.a", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1 } ] },
            { "target": "Child", "property": "Transform2D.x,y", "keys": [ { "time": 0, "value": [0, 0] }, { "time": 1, "value": [100, 50] } ] } ] },
          { "name": "spin", "length": 1, "loop": "repeat", "tracks": [
            { "target": "Child", "property": "Transform2D.rotation", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 4 } ] } ] },
          { "name": "bob", "length": 1, "loop": "ping_pong", "tracks": [
            { "target": "Child", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 10 } ] } ] },
          { "name": "blink", "length": 1, "tracks": [
            { "target": "", "property": "Appearance.visible", "update": "discrete",
              "keys": [ { "time": 0, "value": true }, { "time": 0.5, "value": false } ] } ] } ] }
        """;

    private sealed class Heard
    {
        public int Started, Finished;
        public short Last = -1;
    }

    private sealed record Rigged(GameApplication Application, GameWorld World, Entity Root, Entity Child, Heard Heard)
    {
        public Component<AnimationPlayer> Player => Root.Get<AnimationPlayer>();
        public ref Appearance Look => ref Root.Get<Appearance>().Value;
        public ref Transform2D Moved => ref Child.Get<Transform2D>().Value;
    }

    /// <summary>A player on a root with an <see cref="Appearance"/>, over a child called Child.</summary>
    private static Rigged MakeRigged()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var library = application.Resources.Add("ui.anim", AnimationFile.Read(LibraryText, "ui.anim"));
        var root = world.Spawn(Transform2D.At(0, 0), new Appearance(), AnimationPlayer.Of(library));
        var child = world.Spawn(Transform2D.At(0, 0));
        child.SetParent(root);
        child.Name = "Child";
        var heard = new Heard();
        world.Messages.Connect(root.Id, (Entity _, in AnimationPlayer.AnimationStarted _) => heard.Started++);
        world.Messages.Connect(root.Id, (Entity _, in Finished said) =>
        {
            heard.Finished++;
            heard.Last = said.Animation;
        });
        return new Rigged(application, world, root, child, heard);
    }

    /// <summary>What graphs call, on the thing itself.</summary>
    private static void PlaysByTheThing()
    {
        var it = MakeRigged();
        it.Root.PlayAnimation("fade");
        it.Root.PlayAnimationNext("blink");
        Apps.Steps(it.World, 2);
        Check(it.Root.CurrentAnimation() == "fade", "a thing plays an animation by its name");
        Near(0.5f, it.Look.Modulate.A, "half way");
        it.Root.PauseAnimation();
        Apps.Steps(it.World, 4);
        Near(0.5f, it.Look.Modulate.A, "held it stays there");
        it.Player.Value.Paused = false;
        Apps.Steps(it.World, 3);
        Check(it.Root.CurrentAnimation() == "blink", "the next one follows");
        it.Root.StopAnimation();
        it.World.Step();
        Check(!it.Player.Value.Playing, "and it stops");
    }

    private static void PlaysAndSays()
    {
        var it = MakeRigged();
        it.Player.Play("fade");
        it.World.Step();
        Check(it.Heard.Started == 1, "said it started");
        Near(0.25f, it.Look.Modulate.A, "its own property a quarter along");
        Near(25, it.Moved.X, "the child's x a quarter along");
        Near(12.5f, it.Moved.Y, "the child's y a quarter along");
        Apps.Steps(it.World, 3);
        Check(!it.Player.Value.Playing, "stopped at the end");
        Check(it.Player.CurrentName == "fade", "still names what it played");
        Check(it.Look.Modulate.A == 1, "at the end");
        Check(it.Heard.Finished == 1 && it.Heard.Last == 0, "said it finished, and what");
    }

    private static void LoopsBouncesAndQueues()
    {
        var it = MakeRigged();
        it.Player.Play("spin");
        Apps.Steps(it.World, 5);
        Near(1, it.Moved.Rotation, "a second and a quarter in: a quarter round again");
        Check(it.Heard.Finished == 0, "a loop never finishes");
        it.Player.Play("bob");
        Apps.Steps(it.World, 6);
        Near(5, it.Moved.Y, "a second and a half: half way back");
        it.Player.Play("fade");
        it.Player.Queue("blink");
        Apps.Steps(it.World, 4);
        Check(it.Player.CurrentName == "blink" && it.Player.Value.Playing, "the queued one follows");
    }

    private static void AutoplaysPausesAndSeeks()
    {
        var it = MakeRigged();
        it.Player.SetAutoplay("blink");
        it.World.Step();
        Check(it.Look.Visible, "started by itself");
        it.World.Step();
        Check(!it.Look.Visible, "a discrete track jumps");
        it.Player.Seek(0.25f);
        it.Player.Value.Paused = true;
        it.World.Step();
        Check(it.Look.Visible, "posed where the seek put it, paused");
        Check(it.Player.Value.Position == 0.25f, "held there");
        var library = it.Application.Resources.Get(it.Player.Value.Library)!;
        it.World.ModuleOrAdd<AnimationPlayers>().Pose(it.Root.Id, library.Find("fade")!, 0.5f);
        Near(50, it.Moved.X, "an editor scrubbing poses with no player");
    }

    private static void BackwardsPausedAndQueueForgotten()
    {
        var it = MakeRigged();
        it.Player.PlayBackwards("fade");
        it.World.Step();
        Near(0.75f, it.Player.Value.Position, "from the end, a quarter back");
        Near(75, it.Moved.X, "posed there");
        it.Player.Pause();
        Check(!it.Player.IsPlaying, "paused is not playing");
        it.World.Step();
        Near(0.75f, it.Player.Value.Position, "paused, it holds");
        it.Player.Play();
        Check(it.Player.IsPlaying, "played with no name, it goes on");
        Apps.Steps(it.World, 3);
        Check(it.Player.Value.Position == 0 && it.Moved.X == 0, "back at the start");
        Check(it.Heard.Finished == 1, "finished there");
        it.Player.Play("fade");
        it.Player.Queue("blink");
        it.Player.ClearQueue();
        Apps.Steps(it.World, 5);
        Check(it.Player.CurrentName == "fade", "a queue forgotten is not played");
        var names = it.Player.Names;
        Check(names.Count == 4 && names[1] == "spin", "the names it has");
        Check(it.Player.Has("bob") && !it.Player.Has("walk"), "what it has and has not");
        Check(it.Player.LengthOf("fade") == 1, "how long one lasts");
        Check(!it.Child.Has<AnimationPlayer>(), "an entity with no player has none");
    }

    private const string LibraryUid = "uid://5d0c43b4-7a7e-4c8e-9a51-1f9b0a7e2c11";

    /// <summary>A scene keeps a player's library by its id and what it autoplays, and plays it once read again.</summary>
    private static void ScenesKeepThePlayer()
    {
        File.WriteAllText(Path.Combine(Apps.ProjectFolder, "ui.anim"), LibraryText);
        File.WriteAllText(Path.Combine(Apps.ProjectFolder, "ui.anim.uid"), LibraryUid);
        var (application, world) = Apps.QuarterSecondApp();
        var library = application.Resources.Load<AnimationLibrary>(AssetId.Parse(LibraryUid));
        var root = world.Spawn(Transform2D.At(0, 0), new Appearance(), AnimationPlayer.Of(library));
        root.Get<AnimationPlayer>().SetAutoplay("blink");
        var child = world.Spawn(Transform2D.At(0, 0));
        child.SetParent(root);
        child.Name = "Child";
        child.Add(BoneAttachment3D.Of("Head_jnt"));
        var saved = Scene.Save(world, new SceneSaveOptions { Resources = application.Resources });
        var text = Encoding.UTF8.GetString(saved);
        Check(text.Contains($"\"library\": \"{LibraryUid}\""), "the library by its id: " + text);
        Check(text.Contains("\"autoplay\": 3") && !text.Contains("posed_look"), "what it autoplays, and not what the engine works out");
        application.SetState(new Empty());
        var again = application.State!.World;
        var roots = Scene.Load(again, saved, new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
        Apps.Steps(again, 2);
        Check(roots.Count == 1 && roots[0].Get<AnimationPlayer>().CurrentName == "blink", "read again, it plays by itself");
        Check(!roots[0].Get<Appearance>().Value.Visible, "and poses what it plays");
        Check(text.Contains("\"bone\": \"Head_jnt\"") && roots[0].Children[0].Get<BoneAttachment3D>().Value.BoneName == "Head_jnt",
              "what hangs from a bone names it: " + text);
    }

    private static void EditorsAddAndScrub()
    {
        var it = MakeRigged();
        var library = it.Application.Resources.Get(it.Player.Value.Library)!;
        var made = library.AddClip("shake");
        var track = made.EnsureTrack("Child", "Transform2D.x");
        Check(ReferenceEquals(track, made.EnsureTrack("Child", "Transform2D.x")), "the same track found again");
        track.SetKey(new AnimationKey(1, TrackValue.Of(10f)));
        track.SetKey(new AnimationKey(0, TrackValue.Of(0f)));
        Check(track.SetKey(new AnimationKey(1.0001f, TrackValue.Of(20f))) == 1, "a key at the same time replaced");
        Check(track.Keys.Count == 2 && track.Keys[1].Value.Number == 20, "two keys, the last one new");
        library.RenameClip(library.IndexOf("shake"), "wobble");
        library.Touched();
        var players = it.World.ModuleOrAdd<AnimationPlayers>();
        players.Pose(it.Root.Id, library.Find("wobble")!, 0.5f);
        Near(10, it.Moved.X, "scrubbed half way");
        library.RemoveClip(library.IndexOf("wobble"));
        Check(library.Find("wobble") == null, "removed");
        var grandchild = it.World.Spawn(Transform2D.At(0, 0));
        grandchild.SetParent(it.Child);
        Check(players.TargetPath(it.Root.Id, grandchild.Id) == null, "one with no name has no path");
        grandchild.Name = "Hand";
        Check(players.TargetPath(it.Root.Id, grandchild.Id) == "Child/Hand", "names down from the root");
        Check(players.TargetPath(it.Root.Id, it.Root.Id) == "", "the root is empty");
        Check(players.TargetPath(it.Child.Id, it.Root.Id) == null, "one not under it has none");
    }

    private const string BonesText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "raise", "length": 1, "tracks": [
            { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 1, 0] }, { "time": 1, "value": [0, 3, 0] } ] },
            { "target": "Rig", "bone": "Arm", "property": "rotation",
              "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0, "w": 1 } }, { "time": 1, "value": { "x": 0, "y": 0, "z": 0.70710678, "w": 0.70710678 } } ] } ] },
          { "name": "lift", "length": 1, "loop": "repeat", "tracks": [
            { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 2, 0] } ] },
            { "target": "Rig", "bone": "Tail", "property": "position", "keys": [ { "time": 0, "value": [9, 9, 9] } ] },
            { "target": "", "property": "Transform3D.position", "keys": [ { "time": 0, "value": [4, 0, 0] } ] } ] } ] }
        """;

    private sealed record Boned(GameApplication Application, GameWorld World, Entity Root, Entity Rig)
    {
        public Component<AnimationPlayer> Player => Root.Get<AnimationPlayer>();
        public BoneTransform Bone(int bone) => World.ModuleOrAdd<SkeletonPoses>().Of(Rig.Id)!.Locals[bone];
    }

    /// <summary>A player over a skeleton of hips and an arm a metre above them, called Rig.</summary>
    private static Boned MakeBoned()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var skeleton = application.Resources.Add("rig", new Skeleton([new Bone("Hips"), new Bone("Arm", 0) { Rest = BoneTransform.At(new Vector3(0, 1, 0)) }]));
        var library = application.Resources.Add("rig.anim", AnimationFile.Read(BonesText, "rig.anim"));
        var root = world.Spawn(Transform3D.At(0, 0, 0), AnimationPlayer.Of(library));
        var rig = world.Spawn(Transform3D.At(0, 0, 0), Skeleton3D.Of(skeleton));
        rig.SetParent(root);
        rig.Name = "Rig";
        return new Boned(application, world, root, rig);
    }

    private static void BonesMoveAndWriteBack()
    {
        var it = MakeBoned();
        it.Player.Play("raise");
        it.World.Step();
        Near(new Vector3(0, 1.5f, 0), it.Bone(1).Translation, "the arm a quarter up");
        Apps.Steps(it.World, 3);
        Near(new Vector3(0, 3, 0), it.Bone(1).Translation, "the arm all the way up");
        Near(-Vector3.UnitX, Vector3.Transform(Vector3.UnitY, it.Bone(1).Rotation), "the arm turned a quarter");
        Near(Vector3.Zero, it.Bone(0).Translation, "the hips not moved");
        var pose = it.World.ModuleOrAdd<SkeletonPoses>().Of(it.Rig.Id)!;
        Near(new Vector3(0, 3, 0), pose.Globals[1].Translation, "the arm's place in the skeleton worked out");
        var text = AnimationFile.Write(it.Application.Resources.Get(it.Player.Value.Library)!);
        Check(text.Contains("\"bone\": \"Arm\""), "written with its bone");
        var copy = AnimationFile.Read(text, "copy.anim");
        Check(copy.Clips[0].BoneTrackOf("Rig", "Arm", "rotation")?.Keys.Count == 2, "read back with its bone");
        Check(copy.Clips[0].TrackOf("Rig", "rotation") == null, "not a property's track");
    }

    private static void BonesAreFoundHoweverDeep()
    {
        var it = MakeBoned();
        var holder = it.World.Spawn(Transform3D.At(0, 0, 0));
        var above = holder;
        for (var link = 0; link < 100; link++)
        {
            var next = it.World.Spawn(Transform3D.At(1, 0, 0));
            next.SetParent(above);
            above = next;
        }
        it.Root.SetParent(above);
        var bones = new Fluxion.Animation.Animators.AvatarBones(it.World, it.World.ModuleOrAdd<Fluxion.Animation.Avatars.AvatarWorld>(), it.World.ModuleOrAdd<Transforms3D>(), it.World.ModuleOrAdd<SkeletonPoses>());
        Check(bones.Named(holder.Id, "Arm") is { IsBone: true, Bone: 1 } arm && arm.Entity == it.Rig.Id, "a bone is found by its name under a hundred entities");
        Check(bones.Named(holder.Id, "Tail") is null, "and one that is nowhere is not");
    }

    private const string MorphsText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "smile", "length": 1, "tracks": [
            { "target": "Face", "morph": "Smile", "property": "weight", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 1 } ] },
            { "target": "Face", "morph": "Frown", "property": "weight", "keys": [ { "time": 0, "value": 1 } ] } ] } ] }
        """;

    private static void MorphsMoveAndWriteBack()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var morphs = application.Resources.Add("face", new MorphSet(["Smile"]));
        var library = application.Resources.Add("face.anim", AnimationFile.Read(MorphsText, "face.anim"));
        var root = world.Spawn(Transform3D.At(0, 0, 0), AnimationPlayer.Of(library));
        var face = world.Spawn(Transform3D.At(0, 0, 0), MorphWeights3D.Of(morphs));
        face.SetParent(root);
        face.Name = "Face";
        root.Get<AnimationPlayer>().Play("smile");
        world.Step();
        Near(0.25f, face.Get<MorphWeights3D>().Value.Weights[0], "the morph a quarter along", 1e-5f);
        Apps.Steps(world, 3);
        Check(face.Get<MorphWeights3D>().Value.Weights[0] == 1, "all the way");
        Check(face.Get<MorphWeights3D>().Value.Weights[1] == 0, "a morph the mesh has not moves nothing");
        var text = AnimationFile.Write(application.Resources.Get(library)!);
        Check(text.Contains("\"morph\": \"Smile\""), "written with its morph");
        var copy = AnimationFile.Read(text, "copy.anim");
        Check(copy.Clips[0].MorphTrackOf("Face", "Smile")?.Keys.Count == 2 && copy.Clips[0].TrackOf("Face", "weight") == null, "read back with its morph");
    }

    private static void ChangesFade()
    {
        var it = MakeBoned();
        it.Player.Play("raise");
        Apps.Steps(it.World, 4);
        Near(new Vector3(0, 3, 0), it.Bone(1).Translation, "raised");
        it.Player.Play("lift", 1);
        it.World.Step();
        Near(new Vector3(0, 2.5f, 0), it.Bone(1).Translation, "the arm only the old moved, toward its rest");
        Near(new Vector3(0, 0.5f, 0), it.Bone(0).Translation, "the hips only the new moves, from rest");
        Near(new Vector3(4, 0, 0), it.Root.Get<Transform3D>().Value.Position, "a property comes in at once");
        Apps.Steps(it.World, 3);
        Near(new Vector3(0, 1, 0), it.Bone(1).Translation, "the arm back at rest");
        SameTurn(Quaternion.Identity, it.Bone(1).Rotation, "its turn back at rest");
        Near(new Vector3(0, 2, 0), it.Bone(0).Translation, "the hips where the new says");
        Check(it.Player.Value.FadeLength == 0, "the fade done");
        it.Player.Value.DefaultBlend = 0.5f;
        it.Player.Play("raise");
        it.World.Step();
        Check(it.Player.Value.FadeLength > 0, "its default fades");
        it.Player.Play("lift", 0);
        it.World.Step();
        Check(it.Player.Value.FadeLength == 0, "nought cuts");
        Near(new Vector3(0, 2, 0), it.Bone(0).Translation, "cut straight to it");
    }

    private const string BlendsText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "slow", "length": 1, "loop": "repeat", "tracks": [
            { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 0, 0] }, { "time": 1, "value": [0, 2, 0] } ] } ] },
          { "name": "fast", "length": 0.5, "loop": "repeat", "tracks": [
            { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [2, 0, 0] }, { "time": 0.5, "value": [2, 2, 0] } ] },
            { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 4, 0] } ] } ] },
          { "name": "wave", "length": 1, "loop": "repeat", "tracks": [
            { "target": "Rig", "bone": "Arm", "property": "position", "keys": [ { "time": 0, "value": [0, 5, 0] } ] },
            { "target": "Rig", "bone": "Hips", "property": "position", "keys": [ { "time": 0, "value": [0, 7, 0] } ] } ] },
          { "name": "lean", "length": 1, "loop": "repeat", "tracks": [
            { "target": "Rig", "bone": "Hips", "property": "rotation", "keys": [ { "time": 0, "value": { "x": 0, "y": 0, "z": 0.70710678, "w": 0.70710678 } } ] } ] } ],
          "blend_spaces": [ { "name": "move", "points": [ { "animation": "slow", "at": 0 }, { "animation": "fast", "at": 1 } ] } ],
          "masks": [ { "name": "arm", "bones": [ { "target": "Rig", "bone": "Arm" } ] }, { "name": "hips alone", "bones": [ { "target": "Rig", "bone": "Hips" } ], "below": false } ] }
        """;

    private sealed record Layered(Boned Boned, Entity LayerEntity)
    {
        public GameWorld World => Boned.World;
        public Component<AnimationPlayer> Player => Boned.Player;
        public Component<AnimationPlayer> Layer => LayerEntity.Get<AnimationPlayer>();
        public BoneTransform Bone(int bone) => Boned.Bone(bone);
    }

    /// <summary>The skeleton's player playing the blends, with a layer over it.</summary>
    private static Layered MakeLayered()
    {
        var boned = MakeBoned();
        var library = boned.Application.Resources.Add("blends.anim", AnimationFile.Read(BlendsText, "blends.anim"));
        boned.Player.Value.Library = library;
        var layer = boned.World.Spawn(AnimationPlayer.LayerOf(boned.Root.Id, library));
        return new Layered(boned, layer);
    }

    private static void BlendSpacesPlayInStep()
    {
        var it = MakeLayered();
        Check(it.Player.Has("move"), "a space is played by its name");
        it.Player.Value.SetBlend(0.5f);
        Near(0.75f, it.Player.LengthOf("move"), "it lasts as long as its clips, each as far as it is played", 1e-5f);
        it.Player.Play("move");
        it.World.Step();
        Near(new Vector3(1, 2f / 3, 0), it.Bone(1).Translation, "between the two, a third through each");
        Near(new Vector3(0, 2, 0), it.Bone(0).Translation, "the hips only one moves, half from rest");
        it.Player.Value.SetBlend(1);
        it.World.Step();
        Near(new Vector3(0, 4, 0), it.Bone(0).Translation, "the fast one alone at its point");
        it.Player.Value.SetBlend(3);
        it.World.Step();
        Check(it.Bone(1).Translation.X == 2, "past the last point, the last");
        var copy = AnimationFile.Read(AnimationFile.Write(it.Boned.Application.Resources.Get(it.Player.Value.Library)!), "copy.anim");
        Check(copy.FindSpace("move")!.Points.Count == 2 && copy.FindSpace("move")!.Points[1].At.X == 1, "a space written back");
        Check(!copy.FindMask("hips alone")!.Below, "a mask's below written back");
        Check(copy.FindMask("arm")!.Bones[0].Bone == "Arm", "a mask's bones written back");
    }

    private static void LayersMaskAndWeigh()
    {
        var it = MakeLayered();
        it.Player.Play("slow");
        it.Layer.SetMask("arm");
        it.Layer.Play("wave");
        it.World.Step();
        Near(new Vector3(0, 5, 0), it.Bone(1).Translation, "the layer over the arm");
        Near(Vector3.Zero, it.Bone(0).Translation, "the hips are not in its mask");
        it.Layer.Value.Weight = 0.5f;
        it.World.Step();
        Near(new Vector3(0, 3, 0), it.Bone(1).Translation, "half way over");
        it.Layer.Stop();
        it.World.Step();
        Near(new Vector3(0, 1.5f, 0), it.Bone(1).Translation, "a layer stopped shows no more");
        it.Layer.SetMask("hips alone");
        it.Layer.Value.Weight = 1;
        it.Layer.Play("wave");
        it.World.Step();
        Near(new Vector3(0, 7, 0), it.Bone(0).Translation, "the hips alone");
        var arm = it.Bone(1).Translation;
        Check(arm.X == 0 && arm.Y <= 2 + 1e-4f, "not what hangs from them");
        it.Layer.SetMask("gone");
        it.World.Step();
        Near(Vector3.Zero, it.Bone(0).Translation, "a mask its library has not moves nothing");
    }

    private static void AdditiveLayersAndFadesIn()
    {
        var it = MakeLayered();
        it.Player.Play("slow");
        it.Layer.Value.Mode = LayerMode.Additive;
        it.Layer.Value.Weight = 0.5f;
        it.Layer.Play("lean");
        it.World.Step();
        SameTurn(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 4), it.Bone(0).Rotation, "half the lean on top");
        Near(new Vector3(0, 0.5f, 0), it.Bone(1).Translation, "the arm as the player has it");
        it.Layer.Stop();
        it.World.Step();
        SameTurn(Quaternion.Identity, it.Bone(0).Rotation, "the lean gone with the layer");
        it.Layer.Value.Mode = LayerMode.Override;
        it.Layer.Value.Weight = 1;
        it.Layer.SetMask("arm");
        it.Layer.Play("wave", 1);
        it.World.Step();
        Near(new Vector3(0, 2.375f, 0), it.Bone(1).Translation, "a layer coming in fades in over what is under it");
        Apps.Steps(it.World, 4);
        Near(new Vector3(0, 5, 0), it.Bone(1).Translation, "all the way in");
    }

    private static void PausedLayerWeightPosesAgain()
    {
        var it = MakeLayered();
        it.Player.Play("slow");
        it.Layer.SetMask("arm");
        it.Layer.Play("wave");
        it.World.Step();
        Near(new Vector3(0, 5, 0), it.Bone(1).Translation, "the layer over the arm");
        it.Player.Pause();
        it.Layer.Pause();
        it.Layer.Value.Weight = 0;
        it.World.Step();
        Near(new Vector3(0, 0.5f, 0), it.Bone(1).Translation, "its weight changed poses it again though paused");
    }
}
