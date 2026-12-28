// SPDX-License-Identifier: MIT OR Apache-2.0
// A game that ends, or that never got to its start: whatever fails at it, all that started is stopped and let go of,
// the first failure is the one that is thrown and the log says the others.
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using TestGame.Plugins;
using TestGame.Plugins.Stumbling;

namespace TestGame.Plugins.Stumbling
{
    /// <summary>Fails wherever it is told to.</summary>
    [Plugin("Stumbler")]
    [DependsOn(typeof(Net.NetPlugin))]
    public sealed class StumblingPlugin : GamePlugin
    {
        /// <summary>What fails the next time it is come to.</summary>
        internal static readonly HashSet<string> Fails = [];

        internal static void At(string step)
        {
            Happened.Log.Add(step);
            if (Fails.Contains(step)) throw new InvalidOperationException(step + " failed");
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
        protected override void OnDeactivated() => StumblingPlugin.At("state left");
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
