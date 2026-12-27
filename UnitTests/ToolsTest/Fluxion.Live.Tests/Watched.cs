// SPDX-License-Identifier: MIT OR Apache-2.0
extern alias game;
using System.Diagnostics;
using Fluxion.Play;
using LiveHost = game::Fluxion.PlayJoin.Live.LiveHost;

namespace Fluxion.Live.Tests;

/// <summary>A game without a window in this program, and what looks into it. Its frames run only while something is waited for.</summary>
internal sealed class Watched : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);
    private readonly string _folder = Directory.CreateTempSubdirectory("Fluxion live Égi út ").FullName;
    private readonly LiveHost _host;

    public Watched(params string[] arguments)
    {
        Application = new(GameApplicationOptions.FromArguments(arguments, new() { Backend = Platform.Backend.None, ProjectRoot = _folder, UserRoot = Path.Combine(_folder, "user") }));
        Live.RowsCame += Rows.Add;
        Live.FoundCame += Found.Add;
        Live.ThingCame += Things.Add;
        Application.SetState(new Level());
        _host = LiveHost.Join(Application, Live.Pipe);
        Until(() => Live.State.World > 0, "the game joins");
    }

    public GameApplication Application { get; }
    public LiveGame Live { get; } = new();
    public Heard<LiveRows> Rows { get; } = new();
    public Heard<LiveFound> Found { get; } = new();
    public Heard<LiveThing> Things { get; } = new();
    public string Folder => _folder;
    public GameWorld World => Application.State!.World;

    /// <summary>Runs frames until something is so.</summary>
    public void Until(Func<bool> isSo, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!isSo())
        {
            if (watch.Elapsed > Patience) throw new TimeoutException("waited in vain until " + what);
            Application.RunFrame();
            Thread.Sleep(1);
        }
        Program.Check(true, what);
    }

    /// <summary>Runs frames for long enough that all that has changed is told several times over.</summary>
    public void Rest(double seconds = 0.4)
    {
        for (var watch = Stopwatch.StartNew(); watch.Elapsed.TotalSeconds < seconds; Thread.Sleep(1)) Application.RunFrame();
    }

    public LiveAnswer Set(ulong id, string path, string? json) => Answer(Live.SetAsync(id, path, json));

    /// <summary>Says that these files are others by now.</summary>
    public LiveFiles ReadAgain(params (string Path, string? Id)[] files) => Answer(Live.ReadAgainAsync(files));

    private T Answer<T>(Task<T> answer)
    {
        for (var watch = Stopwatch.StartNew(); !answer.IsCompleted && watch.Elapsed < Patience; Thread.Sleep(1)) Application.RunFrame();
        return answer.WaitAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
    }

    /// <summary>Writes a file of the project.</summary>
    public void Write(string path, string text) => File.WriteAllText(Path.Combine(_folder, path), text);

    /// <summary>Ends the game's end of the talk.</summary>
    public void Leave() => _host.Dispose();

    public void Dispose()
    {
        _host.Dispose();
        Live.Dispose();
        Application.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    public sealed class Level : GameState;
}

/// <summary>What came of one kind, from another thread.</summary>
internal sealed class Heard<T> where T : class
{
    private readonly List<T> _all = [];

    public void Add(T one)
    {
        lock (_all) _all.Add(one);
    }

    public int Count { get { lock (_all) return _all.Count; } }
    public T? Last { get { lock (_all) return _all.LastOrDefault(); } }

    /// <summary>The last that fits.</summary>
    public T? LastOf(Predicate<T> fits)
    {
        lock (_all) return _all.FindLast(fits);
    }
}
