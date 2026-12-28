// SPDX-License-Identifier: MIT OR Apache-2.0
// A game that ends, or that never got to its start: whatever fails at it, all that started is stopped and let go of,
// the first failure is the one that is thrown and the log says the others.
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using Fluxion.Core.Threading;
using TestGame.Plugins;
using TestGame.Plugins.Stumbling;
using Result = Fluxion.Rhi.Result;
using RhiException = Fluxion.Rhi.RhiException;

namespace TestGame.Plugins.Stumbling
{
    /// <summary>Fails wherever it is told to.</summary>
    [Plugin("Stumbler")]
    [DependsOn(typeof(Net.NetPlugin))]
    public sealed class StumblingPlugin : GamePlugin
    {
        /// <summary>What fails the next time it is come to.</summary>
        internal static readonly HashSet<string> Fails = [];
        /// <summary>What the graphics library says where it fails as the card has stopped; none where it fails of itself.</summary>
        internal static RhiException? Refused;

        internal static void At(string step)
        {
            Happened.Log.Add(step);
            if (Fails.Contains(step)) throw Refused ?? (Exception)new InvalidOperationException(step + " failed");
        }

        public override void Stop() => At("stumbler stopped");
    }

    public sealed class FirstStep : GameService
    {
        protected override void Start() => StumblingPlugin.At("first started");
        protected override void Stop() => StumblingPlugin.At("first stopped");
        protected override void Dispose(bool disposing) => StumblingPlugin.At("first disposed");
    }

    public sealed class SecondStep(FirstStep first) : GameService
    {
        public FirstStep First { get; } = first;
        protected override void Start() => StumblingPlugin.At("second started");
        protected override void Stop() => StumblingPlugin.At("second stopped");
        protected override void Dispose(bool disposing) => StumblingPlugin.At("second disposed");
    }
}

internal static partial class Program
{
    private sealed class LeavingBadly : GameState
    {
        protected override void OnActivated() => World.AddSystem(new LastOfAll());
        protected override void OnDeactivated() => StumblingPlugin.At("state left");
    }

    [RunIn(Phase.Shutdown)]
    internal sealed class LastOfAll : GameSystem
    {
        protected override void Update() => StumblingPlugin.At("world left");
    }

    private static void PluginsStopAllTheSame()
    {
        var project = NewFolder("stumbling");
        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), """{ "fluxion_project": 2, "plugins": { "enabled": ["Net", "Stumbling"] } }""");
        var options = new GameApplicationOptions { Backend = Backend.None, ProjectRoot = project, UserRoot = TestUserFolder, FixedFrameSeconds = FrameSeconds };
        var written = new Collected();
        Fluxion.Core.Diagnostics.Log.AddWriter(written);
        try
        {
            StumblingPlugin.Fails.UnionWith(["second stopped", "first disposed", "stumbler stopped"]);
            var application = new GameApplication(options);
            Happened.Log.Clear();
            application.Dispose();
            Check(Happened.Log.SequenceEqual(["second stopped", "second disposed", "first stopped", "first disposed", "stumbler stopped", "client stopped", "net stopped"]),
                  "one that fails as it stops keeps nothing else from stopping: " + string.Join(", ", Happened.Log));
            Check(((string[])["second stopped", "first disposed", "stumbler stopped"]).All(step => written.Errors.Any(said => said.Contains("Stumbler") && said.Contains(step + " failed"))),
                  "and the log says each, and whose it is: " + string.Join("; ", written.Errors));
            Check(application.Plugins.Enabled.Count == 0 && !application.Plugins.TryGetService<FirstStep>(out _), "nothing of them is left");

            StumblingPlugin.Fails.Add("state left");
            Happened.Log.Clear();
            application = new GameApplication(options);
            application.SetState(new LeavingBadly());
            var thrown = Thrown(application.Dispose);
            Check(thrown?.Message == "state left failed" && Happened.Log[^1] == "net stopped", $"a state that fails as it is left is thrown once all is let go of: {thrown?.Message}; {string.Join(", ", Happened.Log)}");
            Check(Throws<ObjectDisposedException>(() => application.Resources.Load<string>("res://any")), "the resources among it");

            StumblingPlugin.Fails.Add("second started");
            Happened.Log.Clear();
            thrown = Thrown(() => new GameApplication(options).Dispose());
            Check(thrown?.Message == "second started failed", "a start that fails is what is thrown, whatever else fails after it: " + thrown?.Message);
            Check(Happened.Log.SequenceEqual(["net started", "client started", "first started", "second started", "second disposed", "first stopped", "first disposed", "stumbler stopped", "client stopped", "net stopped"]),
                  "a service that never got to its start is not stopped, only let go of, and the ones before it are stopped: " + string.Join(", ", Happened.Log));
        }
        finally
        {
            StumblingPlugin.Fails.Clear();
            Fluxion.Core.Diagnostics.Log.RemoveWriter(written);
        }
        EndsWithoutItsCard(options);
        IsGivenUpAsItOpens(options);
    }

    /// <summary>A game that opens a little at a time and that nobody wants any more, wherever it was: what started is stopped, and no fault is told.</summary>
    private static void IsGivenUpAsItOpens(GameApplicationOptions options)
    {
        var written = new Collected();
        Fluxion.Core.Diagnostics.Log.AddWriter(written);
        try
        {
            GameApplication? opened = null;
            for (var turns = 1; opened is null; turns++)
            {
                Happened.Log.Clear();
                var opening = new WorkInTurns(() => opened = new GameApplication(options));
                for (var turn = 0; turn < turns; turn++) opening.Continue(TimeSpan.Zero);
                opening.GiveUp();
                if (opened is not null) break;
                var running = Happened.Log.Where(static step => step.EndsWith(" started", StringComparison.Ordinal)).Select(static step => step.Replace(" started", " stopped", StringComparison.Ordinal));
                Check(running.All(Happened.Log.Contains) && written.Errors.Count == 0,
                      $"a game given up after {turns} turns of its opening is let go of without a word: {string.Join(", ", Happened.Log)}; {string.Join("; ", written.Errors)}");
            }
            opened.Dispose();
        }
        finally
        {
            Fluxion.Core.Diagnostics.Log.RemoveWriter(written);
        }
    }

    /// <summary>The graphics card stopped: a game that ends has no use for it any more, so that is no fault, and the log says it in a line. A device that is
    /// watched says so by the result, and one that is not only in words.</summary>
    private static void EndsWithoutItsCard(GameApplicationOptions options)
    {
        RhiException[] refusals = [new(Result.DeviceLost, ""), new(Result.Failed, "the graphics card stopped: it was taken out (making a buffer)")];
        foreach (var refused in refusals)
            foreach (var step in (string[])["second disposed", "state left", "world left"])
            {
                var (thrown, warnings, errors) = EndedAt(options, step, refused);
                Check(thrown is null && errors.Count == 0 && warnings == 1 && Happened.Log[^1] == "net stopped",
                      $"{step} without a graphics card ({refused.Result}), the game ends as any does and says so once: thrown {thrown?.Message ?? "nothing"}, {warnings} warnings, errors: {string.Join("; ", errors)}");
            }
        var other = new RhiException(Result.Failed, "no buffer is that large");
        Check(EndedAt(options, "world left", other).Thrown?.InnerException == other, "what the card refuses for another reason is a fault as before");
    }

    /// <summary>A game that is left and lets go of all, with <paramref name="refused"/> thrown at one step of it.</summary>
    private static (Exception? Thrown, int Warnings, List<string> Errors) EndedAt(GameApplicationOptions options, string step, RhiException refused)
    {
        var written = new Collected();
        var application = new GameApplication(options);
        application.SetState(new LeavingBadly());
        // A world that was never begun has nothing to end.
        application.RunFrame();
        Fluxion.Core.Diagnostics.Log.AddWriter(written);
        var warnings = Fluxion.Core.Diagnostics.Log.WarningCount;
        Happened.Log.Clear();
        (StumblingPlugin.Refused, _) = (refused, StumblingPlugin.Fails.Add(step));
        try
        {
            var thrown = Thrown(application.Dispose);
            return (thrown, Fluxion.Core.Diagnostics.Log.WarningCount - warnings, written.Errors);
        }
        finally
        {
            StumblingPlugin.Refused = null;
            StumblingPlugin.Fails.Clear();
            Fluxion.Core.Diagnostics.Log.RemoveWriter(written);
        }
    }

    private static Exception? Thrown(Action act)
    {
        try
        {
            act();
            return null;
        }
        catch (Exception failure)
        {
            return failure;
        }
    }
}
