// SPDX-License-Identifier: MIT OR Apache-2.0
// What a game's plugins make while its window and its graphics device open: whoever begins a part gets that one, what nobody
// takes is let go of, and what goes wrong is told to who takes it alone.
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.Project;
using TestGame.Plugins;

namespace TestGame.Plugins.Preparing
{
    /// <summary>Begins with a part while the window opens, and takes it as it starts.</summary>
    [Plugin("Preparing")]
    public sealed class PreparingPlugin : GamePlugin
    {
        private bool _hasPrepared;

        public override void Prepare(PreparedParts parts)
        {
            _hasPrepared = true;
            Happened.Log.Add(parts.PlaysSound ? "prepares, with sound" : "prepares, without sound");
            parts.Begin(() => "made ahead");
        }

        public override void Start(PluginContext context) => Happened.Log.Add($"starts, {(_hasPrepared ? "prepared" : "not prepared")}: {context.Application?.Prepared.Take<string>() ?? "nothing"}");
    }
}

internal static partial class Program
{
    private sealed class Prepared(Action disposed) : IDisposable
    {
        public void Dispose() => disposed();
    }

    private static void PreparedParts()
    {
        const int WaitedMilliseconds = 10_000;
        var (made, disposed) = (0, 0);
        Prepared Make()
        {
            Interlocked.Increment(ref made);
            return new(() => Interlocked.Increment(ref disposed));
        }

        using (var parts = new PreparedParts())
        {
            Check(parts.Take<Prepared>() is null, "a part that nobody began is none");
            parts.Begin(Make);
            using (var taken = parts.Take<Prepared>()) Check(taken is not null && made == 1, "it is given as it was begun");
            Check(parts.Take<Prepared>() is null, "and only once");
            parts.Begin<string>(() => throw new IOException("no such thing"));
            try
            {
                parts.Take<string>();
                Check(false, "what went wrong is thrown to who takes it");
            }
            catch (IOException) { }
            parts.Begin<string>(() => throw new IOException("nobody hears of this"));
            disposed = 0;
            parts.Begin(Make);
        }
        Check(SpinWait.SpinUntil(() => Volatile.Read(ref disposed) == 1, WaitedMilliseconds), "a part that nobody took is let go of");

        // A window that no frame was drawn for is not shown.
        var project = NewFolder("prepared");
        File.WriteAllText(Path.Combine(project, ProjectFile.FileName), """{ "fluxion_project": 2, "plugins": { "enabled": ["Preparing"] } }""");
        string[] In(Fluxion.Platform.Backend window, float? step)
        {
            Happened.Log.Clear();
            using (new GameApplication(new() { Backend = window, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 32, ProjectRoot = project, UserRoot = TestUserFolder, FixedFrameSeconds = step })) { }
            return [.. Happened.Log];
        }
        var windowed = In(Fluxion.Platform.Backend.Auto, step: null);
        Check(windowed.SequenceEqual(["prepares, with sound", "starts, prepared: made ahead"]), "the plugin that prepared is the one that starts: " + string.Join(", ", windowed));
        var stepped = In(Fluxion.Platform.Backend.Auto, FrameSeconds);
        Check(stepped.SequenceEqual(["prepares, without sound", "starts, prepared: made ahead"]), "one that runs in fixed steps is not heard: " + string.Join(", ", stepped));
        var alone = In(Fluxion.Platform.Backend.None, step: null);
        Check(alone.SequenceEqual(["starts, not prepared: nothing"]), "with no window nothing is prepared: " + string.Join(", ", alone));
    }
}
