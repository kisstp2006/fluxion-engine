// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Libraries and controllers whose files change while they are played: what plays goes on in the new ones from where it was.</summary>
internal static class ReadAgainTests
{
    private const string LibraryPath = "res://again.anim", ControllerPath = "res://again.animator", OverridePath = "res://over.animator";

    public static void Run()
    {
        APlayerGoesOn();
        AnAnimatorGoesOn();
        ACrossedOneIsWhereItWent();
        AnOverrideFollowsItsBase();
        ManyAreExchangedSoon();
    }

    /// <summary>A clip a second long that takes the place's x to <paramref name="to"/>.</summary>
    private static string Clip(string name, float to) => $$"""
        { "name": "{{name}}", "length": 1, "loop": "repeat", "tracks": [ { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": {{to}} } ] } ] }
        """;

    private static string Library(params string[] clips) => $$"""{ "fluxion_animation": 1, "animations": [ {{string.Join(", ", clips)}} ] }""";

    private static void Write(string path, string text) => File.WriteAllText(Path.Combine(Apps.ProjectFolder, path["res://".Length..]), text);

    private static void Change(GameApplication application, string path, string text)
    {
        Write(path, text);
        var outcome = application.Resources.Reload([path]);
        application.Resources.FinishAll();
        Check(outcome.IsDone && outcome.Read.SequenceEqual([path]), $"{path} is read again");
    }

    internal static List<string> WarningsOf(Action act)
    {
        var said = new List<string>();
        var listener = new Listener(said);
        Log.AddWriter(listener);
        try
        {
            act();
        }
        finally
        {
            Log.RemoveWriter(listener);
        }
        return said;
    }

    private sealed class Listener(List<string> said) : LogWriter
    {
        public override void Write(in LogEntry entry)
        {
            if (entry.Level == LogLevel.Warning) said.Add(entry.Text);
        }
    }

    private static void APlayerGoesOn()
    {
        var (application, world) = Apps.QuarterSecondApp();
        Write(LibraryPath, Library(Clip("idle", 0), Clip("walk", 100), Clip("run", 200)));
        var library = application.Resources.Load<AnimationLibrary>(LibraryPath);
        Entity Spawn() => world.Spawn(Transform2D.At(0, 0), AnimationPlayer.Of(library));
        var (walks, stands, off) = (Spawn(), Spawn(), Spawn());
        foreach (var entity in (Entity[])[walks, stands, off]) entity.Get<AnimationPlayer>().Play("walk");
        Apps.Steps(world, 2);
        ref var placed = ref walks.Get<Transform2D>().Value;
        Near(50, placed.X, "half way before");
        walks.Get<AnimationPlayer>().Queue("run");
        stands.Get<AnimationPlayer>().Pause();
        off.Enabled = false;
        world.Step();
        Near(75, walks.Get<Transform2D>().Value.X, "further");

        Change(application, LibraryPath, Library(Clip("run", 20), Clip("new", 7), Clip("walk", 10), Clip("idle", 0)));
        world.Step();
        Check(walks.Get<AnimationPlayer>().CurrentName == "walk" && walks.Get<AnimationPlayer>().IsPlaying, "it goes on with the clip of the same name, at another place now");
        Near(0, walks.Get<Transform2D>().Value.X % 10, "from where it was, by the new clip's values", 0.01f);
        Check(library is var held && application.Resources.Get(held)!.NameOf(walks.Get<AnimationPlayer>().Value.Next) == "run", "what waits for its turn is by its name too");
        Near(5, stands.Get<Transform2D>().Value.X, "one that is paused is posed again");
        off.Enabled = true;
        world.Step();
        Check(off.Get<AnimationPlayer>().CurrentName == "walk", "one switched off meanwhile goes on once it is on");
        Check(off.Get<Transform2D>().Value.X <= 10, "by the new clip");

        var said = WarningsOf(() => Change(application, LibraryPath, Library(Clip("idle", 0), Clip("run", 20))));
        world.Step();
        Check(!walks.Get<AnimationPlayer>().IsPlaying && walks.Get<AnimationPlayer>().CurrentName == "", "a clip that is there no more is played no more");
        Check(said is [var told] && told.Contains("again.anim") && told.Contains("walk"), "which is told once: " + string.Join("; ", said));
        walks.Get<AnimationPlayer>().Play("run");
        Apps.Steps(world, 2);
        Near(10, walks.Get<Transform2D>().Value.X, "and another can be played");
    }

    private static string Controller(string parameters, string layers, string libraries = "\"res://again.anim\"") =>
        $$"""{ "fluxion_animator": 1, "libraries": [ {{libraries}} ], "parameters": [ {{parameters}} ], "layers": [ {{layers}} ] }""";

    private static string States(string first, params string[] states) =>
        $$"""{ "name": "Base", "machine": { "default": "{{first}}", "states": [ {{string.Join(", ", states)}} ] } }""";

    private static string State(string name, string clip, string transitions = "") => $$"""{ "name": "{{name}}", "motion": "{{clip}}", "transitions": [ {{transitions}} ] }""";

    private static string To(string state, string parameter, float seconds) =>
        $$"""{ "to": "{{state}}", "conditions": [ { "parameter": "{{parameter}}", "mode": "if" } ], "duration": {{FormattableString.Invariant($"{seconds}")}} }""";

    private const string GoAndSpeed = """{ "name": "go", "type": "bool" }, { "name": "speed", "type": "float", "default": 3 }, { "name": "left", "type": "float", "default": 1 }""";
    private const string OtherOrder = """{ "name": "left", "type": "float", "default": 2 }, { "name": "speed", "type": "float", "default": 3 }, { "name": "more", "type": "int", "default": 9 }, { "name": "go", "type": "bool" }""";

    private static (GameApplication Application, GameWorld World, Entity Entity) Animated(string controller)
    {
        var (application, world) = Apps.QuarterSecondApp();
        Write(LibraryPath, Library(Clip("idle", 0), Clip("walk", 100)));
        Write(ControllerPath, controller);
        return (application, world, world.Spawn(Transform2D.At(0, 0), Animator.Of(application.Resources.Load<AnimatorController>(ControllerPath))));
    }

    /// <summary>Counts, for one that keeps something between frames.</summary>
    private sealed class Counts : StateBehaviour
    {
        public int Entered, Updated;
        public override void OnStateEnter(in AnimatorStateContext context) => Entered++;
        public override void OnStateUpdate(in AnimatorStateContext context) => Updated++;
    }

    private static void AnAnimatorGoesOn()
    {
        var (application, world, entity) = Animated(Controller(GoAndSpeed, States("Idle", State("Idle", "idle", To("Walk", "go", 0)), State("Walk", "walk"))));
        world.Step();
        var animator = entity.Get<Animator>();
        var counts = new Counts();
        animator.AddBehaviour(AnimatorState.Of("Base/Walk"), counts);
        animator.SetValue("go", 1);
        animator.SetValue("speed", 5);
        Apps.Steps(world, 3);
        Near(50, entity.Get<Transform2D>().Value.X, "walking");
        var updated = counts.Updated;
        Check(counts.Entered == 1 && updated > 0, "its behaviour runs");

        // Another first state, another order, one more state and other defaults.
        Change(application, ControllerPath, Controller(OtherOrder, States("New", State("New", "idle"), State("Walk", "walk"), State("Idle", "idle", To("Walk", "go", 0)))));
        world.Step();
        Check(animator.IsInState(AnimatorState.Of("Base/Walk")), "in the state it was in");
        Near(75, entity.Get<Transform2D>().Value.X, "as far through it as it was");
        Check(animator.GetValue("speed") == 5 && animator.GetValue("go") == 1, "what was set stays set, wherever it stands now");
        Check(animator.GetValue("left") == 2 && animator.GetValue("more") == 9, "what nobody set is as the file has it");
        Check(counts.Entered == 1 && counts.Updated > updated, "and what was added to its state goes on, not entered again");

        // Its library read again: the animator plays the new clip from where it is.
        Change(application, LibraryPath, Library(Clip("walk", 10), Clip("idle", 0)));
        world.Step();
        Near(0, entity.Get<Transform2D>().Value.X % 10, "the clip's new values, still as far through it", 0.01f);
        world.Step();
        Near(2.5f, entity.Get<Transform2D>().Value.X, "and on by them");

        Change(application, ControllerPath, Controller(OtherOrder, States("New", State("New", "idle"))));
        world.Step();
        Check(animator.IsInState(AnimatorState.Of("Base/New")), "a state that is there no more: it begins in the first");
        Check(animator.GetValue("speed") == 5, "with what was set all the same");
    }

    private static void ACrossedOneIsWhereItWent()
    {
        string Text(float seconds) => Controller(GoAndSpeed, States("Idle", State("Idle", "idle", To("Walk", "go", seconds)), State("Walk", "walk")));
        var (application, world, entity) = Animated(Text(10));
        world.Step();
        var animator = entity.Get<Animator>();
        animator.SetValue("go", 1);
        Apps.Steps(world, 3);
        Check(animator.IsInTransition(), "on its way");
        Change(application, ControllerPath, Text(20));
        world.Step();
        Check(!animator.IsInTransition() && animator.IsInState(AnimatorState.Of("Base/Walk")), "it is where it was going");
        Near(75, entity.Get<Transform2D>().Value.X, "as far as it was in that");
    }

    private static void AnOverrideFollowsItsBase()
    {
        string Base(float seconds) => Controller(GoAndSpeed, States("Idle", State("Idle", "idle", To("Walk", "go", seconds)), State("Walk", "walk")));
        var (application, world, _) = Animated(Base(0));
        Write(OverridePath, """{ "fluxion_animator": 1, "base": "res://again.animator", "overrides": [ { "clip": "walk", "with": "idle" } ] }""");
        var entity = world.Spawn(Transform2D.At(0, 0), Animator.Of(application.Resources.Load<AnimatorController>(OverridePath)));
        world.Step();
        var animator = entity.Get<Animator>();
        animator.SetValue("go", 1);
        world.Step();
        Check(animator.IsInState(AnimatorState.Of("Base/Walk")), "it plays its base");
        var graph = animator.Runtime!.Graph;
        Change(application, ControllerPath, Base(4));
        world.Step();
        Check(animator.Runtime!.Graph != graph && animator.IsInState(AnimatorState.Of("Base/Walk")), "and follows it when the base is read again");
    }

    /// <summary>A thousand animators of one controller, for the frame that takes the file in.</summary>
    private static void ManyAreExchangedSoon()
    {
        const int Many = 1000;
        const double MostMilliseconds = 250;
        string Text(float speed) => Controller(GoAndSpeed, States("Idle", State("Idle", "idle", To("Walk", "go", speed)), State("Walk", "walk")));
        var (application, world, _) = Animated(Text(0));
        var controller = application.Resources.Load<AnimatorController>(ControllerPath);
        for (var at = 0; at < Many; at++) world.Spawn(Transform2D.At(0, 0), Animator.Of(controller));
        Apps.Steps(world, 4);
        Change(application, ControllerPath, Text(1));
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        world.Step();
        var took = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Console.WriteLine($"{Many} animators go on in a controller read again: {took:F1} ms");
        Check(took < MostMilliseconds, $"{Many} animators are made anew soon: {took:F1} ms");
    }
}
