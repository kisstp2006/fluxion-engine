// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Application;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Animators through a whole application, a quarter of a second a frame, on a 2D entity's place: controllers
/// read and flattened, parameters, transitions with conditions, exit times, durations and offsets, Any State, entries,
/// exits and sub-machines, interruption, blend trees, layers, speeds, cycle offsets, override controllers, behaviours,
/// messages, clip events, inertialisation, culling, and no allocation a frame.</summary>
internal static class AnimatorTests
{
    public static void Run()
    {
        ReadsAndFlattens();
        StartsInItsDefault();
        ConditionsTakeItAcross();
        TriggersAnyStateAndExitTime();
        EntriesExitsAndSubMachines();
        TransitionsAreCutInto();
        BlendTreesWeighAndKeepInStep();
        TwoDimensionalAndDirectTrees();
        LayersMaskWeighAddAndSync();
        SpeedsOffsetsAndTimeParameters();
        OverrideControllersPlayTheirOwn();
        BehavioursMessagesAndEvents();
        ScriptsPlayAndCrossFade();
        InertialisationDiesAway();
        CullingSkipsAndCatchesUp();
        NothingIsAllocatedAFrame();
    }

    /// <summary>Clips on a 2D entity's place and turn: still, walking a hundred a second, running two hundred, and a
    /// jump up ten that plays once.</summary>
    private const string MovesText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "idle", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] } ] },
          { "name": "walk", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 100 } ] },
            { "target": "Child", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] } ],
            "events": [ { "time": 0.5, "name": "step", "number": 1 } ] },
          { "name": "run", "length": 0.5, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 200 } ] } ],
            "events": [ { "time": 0.25, "name": "stride" } ] },
          { "name": "jump", "length": 1, "tracks": [
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 10 } ] } ] },
          { "name": "lean", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.rotation", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 4 } ] },
            { "target": "Child", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 8 }, { "time": 1, "value": 8 } ] } ] },
          { "name": "left", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": -10 }, { "time": 1, "value": -10 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] } ] },
          { "name": "right", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 10 }, { "time": 1, "value": 10 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] } ] },
          { "name": "up", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 10 }, { "time": 1, "value": 10 } ] } ] },
          { "name": "down", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 0 } ] },
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": -10 }, { "time": 1, "value": -10 } ] } ] } ],
          "masks": [ { "name": "child", "targets": [ "Child" ] } ] }
        """;

    /// <summary>The controller the generator writes <c>GameAnimators.Locomotion</c> from.</summary>
    private static readonly string LocomotionText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "locomotion.animator"));

    private sealed record Rigged(GameApplication Application, GameWorld World, Entity Root, Entity Child, Handle<AnimatorController> Controller)
    {
        public Component<Animator> Animator => Root.Get<Animator>();
        public AnimatorInstance Runtime => Animator.Runtime!;
        public ref Transform2D Placed => ref Root.Get<Transform2D>().Value;
        public ref Transform2D ChildPlaced => ref Child.Get<Transform2D>().Value;
    }

    /// <summary>An animator of <paramref name="controller"/>, read from its text, on a 2D root over a child called
    /// Child.</summary>
    private static Rigged MakeRigged(string? controller = null, string name = "locomotion.animator")
    {
        var (application, world) = Apps.QuarterSecondApp();
        application.Resources.Add("moves.anim", AnimationFile.Read(MovesText, "moves.anim"));
        var handle = application.Resources.Add(name, AnimatorFile.Read(controller ?? LocomotionText, name));
        var root = world.Spawn(Transform2D.At(0, 0), Animators.Animator.Of(handle));
        var child = world.Spawn(Transform2D.At(0, 0));
        child.SetParent(root);
        child.Name = "Child";
        return new Rigged(application, world, root, child, handle);
    }

    private static AnimatorState State(string path) => AnimatorState.Of(path);

    private static void ReadsAndFlattens()
    {
        var controller = AnimatorFile.Read(LocomotionText, "locomotion.animator");
        Check(controller.Name == "Locomotion", "named");
        Check(controller.Parameters.Length == 4 && controller.ParameterIndex("jump") == 1, "its parameters, by name");
        Check(controller.Parameters[2].Default == 1, "a flag's default");
        Check(controller.Layers.Length == 1 && controller.LayerIndex("Base") == 0, "its layer");
        Check(controller.States.Length == 3, "its states");
        var move = controller.StateIndex(AnimatorHash.Of("Base/Move"));
        Check(move >= 0 && controller.States[move].Name == "Move", "a state by the hash of its path");
        Check(controller.Motions[controller.States[move].Motion].Kind == MotionKind.Blend1D, "a 1D tree");
        Check(controller.Clips.Length == 4, "each clip once in its table");
        Check(controller.MostLeaves == 2, "the most clips a motion plays");
        Check(controller.Machines[0].Any.Count == 1, "its Any State transition");
        var thrown = false;
        try
        {
            AnimatorFile.Read("""{ "fluxion_animation": 1 }""", "wrong.animator");
        }
        catch (InvalidDataException)
        {
            thrown = true;
        }
        Check(thrown, "what is no controller is not read");
        Check(GameAnimators.Locomotion.Parameters.Jump.Index == controller.ParameterIndex("jump"), "the generator's parameter constants");
        Check(GameAnimators.Locomotion.Parameters.Grounded.Index == 2, "a flag's, typed by its kind");
        Check(GameAnimators.Locomotion.States.BaseMove.Hash == controller.States[move].Hash, "its state constants, by the same hash");
        Check(GameAnimators.Locomotion.Layers.Base == AnimatorLayer.Base, "its layer constants");
    }

    private static void StartsInItsDefault()
    {
        var it = MakeRigged();
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Idle")), "in its default");
        var info = it.Animator.CurrentState();
        Near(0.25f, info.NormalizedTime, "a quarter through");
        Check(info.IsName("Idle") && info.IsTag("still"), "named and tagged");
        Near(0, it.Placed.X, "posed still");
        Check(it.Root.Get<Animator>().Value.Slot > 0, "given its runtime's place");
    }

    private static void ConditionsTakeItAcross()
    {
        var it = MakeRigged();
        var speed = GameAnimators.Locomotion.Parameters.Speed;
        it.World.Step();
        it.Animator.SetFloat(speed, 1);
        it.World.Step();
        Check(it.Animator.IsInTransition(), "a transition begun");
        Check(it.Animator.NextState().IsName("Move"), "to Move");
        Near(0, it.Animator.TransitionProgress(), "not gone yet");
        Near(0, it.Placed.X, "Move begins from its start, unseen");
        it.World.Step();
        Near(0.5f, it.Animator.TransitionProgress(), "half way across");
        // Walk is a quarter through, faded half way from idle's nought.
        Near(12.5f, it.Placed.X, "faded half way");
        it.World.Step();
        Check(!it.Animator.IsInTransition() && it.Animator.IsInState(State("Base/Move")), "in Move once it blended all the way");
        Near(50, it.Placed.X, "walking, half through");
        it.Animator.SetFloat(speed, 0);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Idle")) && !it.Animator.IsInTransition(), "back at once, with no duration");
        Near(0, it.Placed.X, "still again");
    }

    private static void TriggersAnyStateAndExitTime()
    {
        var it = MakeRigged();
        var jump = GameAnimators.Locomotion.Parameters.Jump;
        it.World.Step();
        it.Animator.SetTrigger(jump);
        it.World.Step();
        Check(it.Animator.IsInState(GameAnimators.Locomotion.States.BaseJump), "Any State takes the trigger");
        Check(!it.Runtime.IsTriggerSet(jump), "the trigger spent");
        Near(0, it.Placed.Y, "jumping from its start");
        it.Animator.SetTrigger(jump);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Jump")) && it.Animator.CurrentState().NormalizedTime > 0.2f, "no going to itself");
        Check(it.Runtime.IsTriggerSet(jump), "a trigger nothing takes stays set");
        it.Animator.ResetTrigger(jump);
        Near(2.5f, it.Placed.Y, "a quarter up");
        Apps.Steps(it.World, 2);
        Check(it.Animator.IsInState(State("Base/Jump")), "still jumping before its exit time");
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Idle")), "out at its exit time");
    }

    private const string MachinesText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "go", "type": "bool" }, { "name": "far", "type": "bool" }, { "name": "home", "type": "trigger" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Start",
            "states": [
              { "name": "Start", "motion": "idle", "transitions": [ { "to": "Away", "conditions": [ { "parameter": "go", "mode": "if" } ], "duration": 0 } ] },
              { "name": "Back", "motion": "jump" } ],
            "machines": [ { "name": "Away", "default": "Walk",
              "entry": [ { "to": "Run", "conditions": [ { "parameter": "far", "mode": "if" } ] } ],
              "states": [
                { "name": "Walk", "motion": "walk", "transitions": [ { "exit": true, "conditions": [ { "parameter": "home", "mode": "if" } ], "duration": 0 } ] },
                { "name": "Run", "motion": "run", "transitions": [ { "exit": true, "conditions": [ { "parameter": "home", "mode": "if" } ], "duration": 0 } ] } ],
              "transitions": [ { "to": "Back", "conditions": [ { "parameter": "far", "mode": "if" } ] } ] } ] } } ] }
        """;

    private static void EntriesExitsAndSubMachines()
    {
        var it = MakeRigged(MachinesText, "machines.animator");
        var go = new AnimatorBool(0);
        var far = new AnimatorBool(1);
        var home = new AnimatorTrigger(2);
        it.World.Step();
        it.Animator.SetBool(go, true);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Away/Walk")), "into a machine through its default");
        it.Animator.SetBool(go, false);
        it.Animator.SetTrigger(home);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Start")), "out through its exit to the layer's entry, its default");
        it.Animator.SetBool(far, true);
        it.Animator.SetBool(go, true);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Away/Run")), "an entry transition taken");
        it.Animator.SetBool(go, false);
        it.Animator.SetTrigger(home);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Back")), "out through the machine's own transition");
        Check(!it.Runtime.IsTriggerSet(home), "the trigger spent by the transition that stepped out");
    }

    private const string InterruptedText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "to", "type": "int" } ],
          "layers": [ { "name": "Base", "machine": { "default": "A",
            "states": [
              { "name": "A", "motion": "idle", "transitions": [
                { "to": "B", "conditions": [ { "parameter": "to", "mode": "equals", "value": 1 } ], "duration": 1, "interruption": "current", "ordered_interruption": false },
                { "to": "C", "conditions": [ { "parameter": "to", "mode": "equals", "value": 2 } ], "duration": 1, "interruption": "next" },
                { "to": "D", "conditions": [ { "parameter": "to", "mode": "equals", "value": 3 } ], "duration": 1 } ] },
              { "name": "B", "motion": "right", "transitions": [ { "to": "D", "conditions": [ { "parameter": "to", "mode": "equals", "value": 3 } ], "duration": 1 } ] },
              { "name": "C", "motion": "left", "transitions": [ { "to": "D", "conditions": [ { "parameter": "to", "mode": "equals", "value": 3 } ], "duration": 1 } ] },
              { "name": "D", "motion": "walk" } ] } } ] }
        """;

    private static void TransitionsAreCutInto()
    {
        var to = new AnimatorInt(0);
        // From the state it leaves: A's later transition to D cuts into A to B, its order not kept.
        var it = MakeRigged(InterruptedText, "cut.animator");
        it.World.Step();
        it.Animator.SetInt(to, 1);
        Apps.Steps(it.World, 3);
        Check(it.Animator.NextState().IsName("B"), "going to B");
        Near(5, it.Placed.X, "half way to B's ten");
        it.Animator.SetInt(to, 3);
        it.World.Step();
        Check(it.Animator.CurrentState().IsName("A") && it.Animator.NextState().IsName("D"), "cut into, from A, toward D");
        it.World.Step();
        // D's walk a quarter through, a quarter faded in from the five A to B showed.
        Near(0.75f * 5 + 0.25f * 25, it.Placed.X, "faded from what it showed as it was cut into");
        // With none, nothing cuts in.
        it = MakeRigged(InterruptedText.Replace("\"interruption\": \"current\"", "\"interruption\": \"none\""), "none.animator");
        it.World.Step();
        it.Animator.SetInt(to, 1);
        Apps.Steps(it.World, 2);
        it.Animator.SetInt(to, 3);
        it.World.Step();
        Check(it.Animator.NextState().IsName("B"), "not cut into");
        // From the state it goes to: C's transition to D cuts into A to C.
        it = MakeRigged(InterruptedText, "next.animator");
        it.World.Step();
        it.Animator.SetInt(to, 2);
        Apps.Steps(it.World, 2);
        it.Animator.SetInt(to, 3);
        it.World.Step();
        Check(it.Animator.CurrentState().IsName("C") && it.Animator.NextState().IsName("D"), "C, cut into from, is where it goes from");
    }

    private static void BlendTreesWeighAndKeepInStep()
    {
        var it = MakeRigged();
        var speed = new AnimatorFloat(0);
        it.Animator.Play(State("Base/Move"));
        it.Animator.SetFloat(speed, 1.5f);
        it.World.Step();
        // Walk lasts one second, run half: as far into each, the state lasts three quarters of a second a cycle.
        Near(0.75f, it.Animator.CurrentState().Length, "a cycle as long as its clips are, as far as each plays");
        Near(1f / 3, it.Animator.CurrentState().NormalizedTime, "a third through");
        Near(0.5f * 100 / 3 + 0.5f * 200 / 3, it.Placed.X, "each a third through, half of each");
        it.Animator.SetFloat(speed, 2);
        it.World.Step();
        Near(0.5f, it.Animator.CurrentState().Length, "running alone");
        Near(1f / 3 + 0.5f, it.Animator.CurrentState().NormalizedTime, "on half a cycle");
        it.Animator.SetFloat(speed, 3);
        it.World.Step();
        Near(1f / 3, it.Animator.CurrentState().NormalizedTime % 1, "past its last child, the last alone");
    }

    private const string TreesText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "x", "type": "float" }, { "name": "y", "type": "float" }, { "name": "a", "type": "float" }, { "name": "b", "type": "float" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Simple",
            "states": [
              { "name": "Simple", "motion": { "tree": "simple_directional", "parameters": [ "x", "y" ], "children": [
                { "clip": "idle", "at": [ 0, 0 ] }, { "clip": "right", "at": [ 1, 0 ] }, { "clip": "left", "at": [ -1, 0 ] },
                { "clip": "up", "at": [ 0, 1 ] }, { "clip": "down", "at": [ 0, -1 ] } ] } },
              { "name": "Freeform", "motion": { "tree": "freeform_directional", "parameters": [ "x", "y" ], "children": [
                { "clip": "idle", "at": [ 0, 0 ] }, { "clip": "right", "at": [ 1, 0 ] }, { "clip": "left", "at": [ -1, 0 ] },
                { "clip": "up", "at": [ 0, 1 ] }, { "clip": "down", "at": [ 0, -1 ] } ] } },
              { "name": "Cartesian", "motion": { "tree": "freeform_cartesian", "parameters": [ "x", "y" ], "children": [
                { "clip": "left", "at": [ -1, 0 ] }, { "clip": "right", "at": [ 1, 0 ] } ] } },
              { "name": "Direct", "motion": { "tree": "direct", "children": [
                { "clip": "right", "parameter": "a" }, { "clip": "up", "parameter": "b" } ] } },
              { "name": "Nested", "motion": { "tree": "1d", "parameter": "a", "children": [
                { "clip": "idle", "at": 0 },
                { "tree": "1d", "parameter": "b", "at": 1, "children": [ { "clip": "left", "at": 0 }, { "clip": "right", "at": 1 } ] } ] } } ] } } ] }
        """;

    private static void TwoDimensionalAndDirectTrees()
    {
        var it = MakeRigged(TreesText, "trees.animator");
        var (x, y, a, b) = (new AnimatorFloat(0), new AnimatorFloat(1), new AnimatorFloat(2), new AnimatorFloat(3));
        it.Animator.SetFloat(x, 1);
        it.World.Step();
        Near(10, it.Placed.X, "simple directional: on a child, that child");
        it.Animator.SetFloat(x, 0.5f);
        it.Animator.SetFloat(y, 0.5f);
        it.World.Step();
        Near(5, it.Placed.X, "between two directions and the middle: half right");
        Near(5, it.Placed.Y, "and half up");
        it.Animator.Play(State("Base/Freeform"));
        it.Animator.SetFloat(x, -1);
        it.Animator.SetFloat(y, 0);
        it.World.Step();
        Near(-10, it.Placed.X, "freeform directional: on a child, that child");
        it.Animator.SetFloat(x, 0);
        it.World.Step();
        Near(0, it.Placed.X, "at the middle, the middle");
        Near(0, it.Placed.Y, "the middle's y");
        it.Animator.Play(State("Base/Cartesian"));
        it.Animator.SetFloat(x, 0.5f);
        it.World.Step();
        Near(5, it.Placed.X, "freeform cartesian: three quarters of the way to right");
        it.Animator.Play(State("Base/Direct"));
        it.Animator.SetFloat(a, 1);
        it.Animator.SetFloat(b, 1);
        it.World.Step();
        Near(5, it.Placed.X, "direct: right and up, as much of each, made one");
        Near(5, it.Placed.Y, "up as much");
        it.Animator.SetFloat(b, 0);
        it.World.Step();
        Near(10, it.Placed.X, "right alone");
        Near(0, it.Placed.Y, "and nothing up");
        it.Animator.Play(State("Base/Nested"));
        it.Animator.SetFloat(a, 1);
        it.Animator.SetFloat(b, 0.25f);
        it.World.Step();
        Near(-5, it.Placed.X, "a tree in a tree: three quarters left, a quarter right");
    }

    private const string LayersText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "speed", "type": "float", "default": 1 } ],
          "layers": [
            { "name": "Base", "machine": { "default": "Walk", "states": [
              { "name": "Walk", "motion": "walk" },
              { "name": "Still", "motion": "idle" } ] } },
            { "name": "Lean", "mask": "child", "weight": 0.5, "machine": { "default": "Lean", "states": [ { "name": "Lean", "motion": "lean" } ] } },
            { "name": "Add", "blending": "additive", "weight": 0.5, "machine": { "default": "Right", "states": [ { "name": "Right", "motion": "right" } ] } },
            { "name": "Synced", "synced": "Base", "weight": 0, "motions": { "Walk": "jump", "Still": "up" } } ] }
        """;

    private static void LayersMaskWeighAddAndSync()
    {
        var it = MakeRigged(LayersText, "layers.animator");
        it.World.Step();
        // Walk's 25, with half of right's 10 added.
        Near(30, it.Placed.X, "an additive layer added as far as its weight");
        Near(0, it.Placed.Rotation, "the masked layer turns nothing out of its mask");
        Near(4, it.ChildPlaced.X, "the masked layer moves what is in it, half way");
        it.Animator.SetLayerWeight(new AnimatorLayer(1), 1);
        it.World.Step();
        Near(8, it.ChildPlaced.X, "a layer's weight set");
        it.Animator.SetLayerWeight(new AnimatorLayer(3), 1);
        it.World.Step();
        Check(it.Animator.CurrentState(new AnimatorLayer(3)).IsName("Walk"), "a synced layer is where its layer is");
        Near(0.75f * 10, it.Placed.Y, "playing its own motion for the state, as far through");
        it.Animator.Play(State("Base/Still"));
        it.World.Step();
        Near(10, it.Placed.Y, "and its own for the next");
        Near(0.5f, it.Runtime.LayerWeight(new AnimatorLayer(2)), "a layer's weight from its file");
        Near(1, it.Runtime.LayerWeight(AnimatorLayer.Base), "the base layer's always one");
    }

    private const string SpeedsText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "rate", "type": "float", "default": 2 }, { "name": "at", "type": "float" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Fast", "states": [
            { "name": "Fast", "motion": "walk", "speed": 0.5, "speed_parameter": "rate" },
            { "name": "Offset", "motion": "walk", "cycle_offset": 0.5 },
            { "name": "Scrubbed", "motion": "walk", "time_parameter": "at" } ] } } ] }
        """;

    private static void SpeedsOffsetsAndTimeParameters()
    {
        var it = MakeRigged(SpeedsText, "speeds.animator");
        it.World.Step();
        Near(25, it.Placed.X, "its speed times its parameter: one");
        it.Animator.Value.Speed = 2;
        it.World.Step();
        Near(75, it.Placed.X, "the animator's own speed too");
        it.Animator.Value.Speed = 1;
        it.Animator.Value.Paused = true;
        it.World.Step();
        Near(75, it.Placed.X, "paused, held");
        it.Animator.Value.Paused = false;
        it.Animator.Play(State("Base/Offset"));
        it.World.Step();
        Near(75, it.Placed.X, "a quarter through, half a cycle on");
        it.Animator.Play(State("Base/Scrubbed"));
        it.Animator.SetValue("at", 0.4f);
        it.World.Step();
        Near(40, it.Placed.X, "where its time parameter says");
        Apps.Steps(it.World, 2);
        Near(40, it.Placed.X, "and only there");
    }

    private const string OverrideText = """
        { "fluxion_animator": 1, "base": "locomotion.animator", "libraries": [ "other.anim" ],
          "overrides": [ { "clip": "idle", "with": "hover" } ] }
        """;

    private const string OtherText = """
        { "fluxion_animation": 1, "animations": [
          { "name": "hover", "length": 1, "loop": "repeat", "tracks": [
            { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 3 }, { "time": 1, "value": 3 } ] } ] } ] }
        """;

    private static void OverrideControllersPlayTheirOwn()
    {
        var it = MakeRigged();
        it.Application.Resources.Add("other.anim", AnimationFile.Read(OtherText, "other.anim"));
        var overridden = it.Application.Resources.Add("hover.animator", AnimatorFile.Read(OverrideText, "hover.animator"));
        Check(it.Application.Resources.Get(overridden)!.IsOverride, "an override controller");
        it.Animator.Value.Controller = overridden;
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Idle")), "its base's graph");
        Near(3, it.Placed.Y, "its own clip played for its base's");
        it.Animator.SetFloat(new AnimatorFloat(0), 1);
        Apps.Steps(it.World, 3);
        Check(it.Animator.IsInState(State("Base/Move")), "its base's transitions");
        Near(50, it.Placed.X, "its base's clips where it has none of its own");
    }

    private sealed class Counting : StateBehaviour
    {
        public int Entered, Updated, Exited;
        public override void OnStateEnter(in AnimatorStateContext context) => Entered++;
        public override void OnStateUpdate(in AnimatorStateContext context) => Updated++;
        public override void OnStateExit(in AnimatorStateContext context) => Exited++;
    }

    private static void BehavioursMessagesAndEvents()
    {
        var it = MakeRigged();
        var counting = new Counting();
        it.Animator.AddBehaviour(State("Base/Move"), counting);
        StateBehaviours.Register("counter", () => new Counting());
        var said = new List<string>();
        it.World.Messages.Connect(it.Root.Id, (Entity _, in Animator.StateEntered entered) => said.Add($"in {entered.State == AnimatorHash.Of("Base/Move")}"));
        it.World.Messages.Connect(it.Root.Id, (Entity _, in Animator.StateExited exited) => said.Add("out"));
        it.World.Messages.Connect(it.Root.Id, (Entity _, in Animator.TransitionStarted started) => said.Add("across"));
        it.World.Messages.Connect(it.Root.Id, (Entity _, in ClipEventReached reached) => said.Add(reached.NameText));
        it.World.Step();
        Check(said.SequenceEqual(["in False"]), "told it went into its default: " + string.Join(",", said));
        said.Clear();
        it.Animator.SetFloat(new AnimatorFloat(0), 1);
        it.World.Step();
        // Messages come a kind at a time.
        Check(said.Count == 2 && said.Contains("across") && said.Contains("in True"), "told a transition began, and into what: " + string.Join(",", said));
        Check(counting.Entered == 1 && counting.Updated == 1, "its behaviour entered and updated");
        said.Clear();
        Apps.Steps(it.World, 2);
        Check(said.Contains("out") && said.Contains("step"), "told it left, and walk's step: " + string.Join(",", said));
        Check(counting.Exited == 0 && counting.Updated == 3, "Move's behaviour still updated");
        it.Animator.SetFloat(new AnimatorFloat(0), 0);
        it.World.Step();
        Check(counting.Exited == 1, "and told it left");
        // A player's clip events too.
        var heard = 0;
        var library = it.Application.Resources.Load<AnimationLibrary>("moves.anim");
        var played = it.World.Spawn(Transform2D.At(0, 0), AnimationPlayer.Of(library));
        it.World.Messages.Connect(played.Id, (Entity _, in ClipEventReached reached) => heard += reached.NameText == "step" && reached.Number == 1 ? 1 : 0);
        played.Get<AnimationPlayer>().Play("walk");
        Apps.Steps(it.World, 4);
        Check(heard == 1, "a player tells its clip's events");
        Apps.Steps(it.World, 4);
        Check(heard == 2, "again each time round");
    }

    private static void ScriptsPlayAndCrossFade()
    {
        var it = MakeRigged();
        it.World.Step();
        it.Animator.Play(State("Base/Jump"), normalizedTime: 0.5f);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Jump")), "played at once");
        Near(7.5f, it.Placed.Y, "from half way, on a quarter");
        it.Animator.CrossFade(State("Base/Idle"), 0.5f);
        it.World.Step();
        Check(it.Animator.NextState().IsName("Idle"), "fading to it");
        Near(0.5f, it.Animator.TransitionProgress(), "half way, gone on by the step it was taken at");
        Near(5, it.Placed.Y, "half way between the two");
        Check(it.Root.IsInAnimatorTransition(0), "a graph asks whether it is in a transition");
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Idle")) && !it.Animator.IsInTransition(), "there once it faded all the way");
        it.Root.SetAnimatorFloat("speed", 1);
        Near(1, it.Root.GetAnimatorFloat("speed"), "a graph sets a parameter by name");
        it.Animator.Value.Controller = default;
        it.World.Step();
        Check(it.Animator.Runtime == null, "with no controller, no runtime");
    }

    private const string InertialText = """
        { "fluxion_animator": 1, "libraries": [ "moves.anim" ],
          "parameters": [ { "name": "go", "type": "bool" } ],
          "layers": [ { "name": "Base", "machine": { "default": "Left", "states": [
            { "name": "Left", "motion": "left", "transitions": [
              { "to": "Right", "conditions": [ { "parameter": "go", "mode": "if" } ], "duration": 1, "blend": "inertialize" } ] },
            { "name": "Right", "motion": "right" } ] } } ] }
        """;

    private static void InertialisationDiesAway()
    {
        var it = MakeRigged(InertialText, "inertial.animator");
        Apps.Steps(it.World, 2);
        it.Animator.SetBool(new AnimatorBool(0), true);
        it.World.Step();
        Check(it.Animator.IsInState(State("Base/Right")) && !it.Animator.IsInTransition(), "in the next state at once");
        Near(-10, it.Placed.X, "starting where it was");
        var was = it.Placed.X;
        it.World.Step();
        Check(it.Placed.X > was && it.Placed.X < 10, "the difference dying away");
        Apps.Steps(it.World, 4);
        Near(10, it.Placed.X, "gone once its time is up");
    }

    private static void CullingSkipsAndCatchesUp()
    {
        var it = MakeRigged(LayersText, "culled.animator");
        it.Animator.Value.Culling = AnimatorCulling.CullCompletely;
        it.Animator.Value.Visible = false;
        Apps.Steps(it.World, 2);
        Check(it.Animator.CurrentState().IsNone, "off screen, culled completely, nothing goes on");
        it.Animator.Value.Visible = true;
        it.World.Step();
        Near(0.25f, it.Animator.CurrentState().NormalizedTime, "on screen again, it goes on");
        it.Animator.Value.Culling = AnimatorCulling.CullUpdateTransforms;
        it.Animator.Value.Visible = false;
        var placed = it.Placed.X;
        it.World.Step();
        Near(0.5f, it.Animator.CurrentState().NormalizedTime, "off screen, its states go on");
        Near(placed, it.Placed.X, "but nothing is posed");
        it.Animator.Value.Visible = true;
        var animators = it.World.ModuleOrAdd<AnimatorWorld>();
        animators.Viewer = new Vector3(1000, 0, 0);
        var steps = 0;
        var before = it.Animator.CurrentState().NormalizedTime;
        for (; steps < 4 && it.Animator.CurrentState().NormalizedTime == before; steps++) it.World.Step();
        Check(steps > 1, "far away, it is not updated every frame");
        Near(before + steps * 0.25f, it.Animator.CurrentState().NormalizedTime, "and catches up when it is");
        // What hangs from something far off is as far as that.
        var here = it.Animator.Entity.Get<Transform2D>().Value.Position;
        var far = it.World.Spawn(Transform2D.At(1000, 0));
        it.Animator.Entity.SetParent(far);
        animators.Viewer = new Vector3(here + new Vector2(1000, 0), 0);
        for (var step = 0; step < 2; step++)
        {
            before = it.Animator.CurrentState().NormalizedTime;
            it.World.Step();
            Near(before + 0.25f, it.Animator.CurrentState().NormalizedTime, "seen from beside it, one that hangs from another is updated every frame");
        }
        animators.Viewer = null;
    }

    private static void NothingIsAllocatedAFrame()
    {
        var it = MakeRigged(LayersText, "allocation.animator");
        it.Animator.SetLayerWeight(new AnimatorLayer(3), 1);
        // Whole frames, so the clip events it tells are taken: once its lists have grown, nothing more.
        Apps.Steps(it.World, 128);
        var before = GC.GetTotalAllocatedBytes(precise: true);
        Apps.Steps(it.World, 64);
        var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
        Check(allocated == 0, $"nothing allocated a frame: {allocated} bytes in 64");
    }
}
