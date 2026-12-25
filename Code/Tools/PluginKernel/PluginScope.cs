// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>One plugin while it is on, or the program itself: everything it made, took and started, which all goes with
/// it.</summary>
/// <param name="card">Null for the program itself.</param>
/// <param name="builtOn">The plugins its card put it after, as they were when it was started.</param>
internal sealed class PluginScope(PluginHost host, PluginCard? card, IReadOnlyList<PluginScope> builtOn, PluginCode? code) : IEditorContext
{
    /// <summary>How long its jobs are waited for when it goes.</summary>
    private static readonly TimeSpan JobsMayTake = TimeSpan.FromSeconds(2);

    private static readonly AsyncLocal<bool> Beside = new();

    private readonly Lock _guard = new();
    private readonly List<Owned> _things = [];
    private readonly List<(string Title, Task Work)> _jobs = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly PluginLife _life = new();
    /// <summary>It takes no more work once it is going, but may still ask others for what it needs to let go of its things.</summary>
    private volatile bool _going;
    private bool _closed;

    public string PluginId => card?.Id ?? "";
    public PluginCard? Card => card;
    public PluginCode? Code => code;
    public IReadOnlyList<PluginScope> BuiltOn => builtOn;

    /// <summary>Whether what runs here is work that a plugin runs beside the window.</summary>
    public static bool IsBesideWindow => Beside.Value;

    /// <summary>Cancelled when it goes.</summary>
    public CancellationToken Stopping => _stop.Token;

    /// <summary>It is being started, or something of it is made: what it asks for now it keeps.</summary>
    public bool IsMaking => _making > 0;
    private int _making;

    /// <summary>It is on its way out, or gone.</summary>
    public bool IsGoing => _going;

    /// <summary>Has something of it made, which keeps the services it asks for meanwhile.</summary>
    public void Making(Action make)
    {
        _making++;
        try { make(); }
        finally { _making--; }
    }

    /// <summary>The services it has made, by the ids of their rows.</summary>
    public Dictionary<string, object> Services { get; } = [];

    /// <summary>The services of others that it holds.</summary>
    public List<ServiceUse> Used { get; } = [];

    public IEnumerable<PluginRow> Rows<TKind>() where TKind : RowAttribute => Host.Rows(this, RowAttribute.KindOf<TKind>());

    public PluginRow? FindRow(string id) => Host.FindRow(this, id);

    public T? Make<T>(PluginRow row) where T : class => (T?)Host.Make(this, row, typeof(T));

    public T Service<T>() where T : class => (T)Host.Service(this, typeof(T), needed: true)!;

    public T? FindService<T>() where T : class => (T?)Host.Service(this, typeof(T), needed: false);

    public IDisposable Own(IDisposable thing) => Keep(thing.Dispose);

    public void Own(Action undo) => Keep(undo);

    public IDisposable Add(string kind, string id, object made)
    {
        var given = new RowCard(kind, RowCard.FullId(PluginId, id), made.GetType().FullName!, new Dictionary<string, string>(), null, null);
        var row = new PluginRow(PluginId, card is { Place.Ours: false } ? given.WithPlace() : given);
        Host.Add(this, row, made);
        return Keep(() => host.Remove(this, row));
    }

    public void WhenReady(Action act) => Host.DoLater(this, act);

    public Task Run(string title, Func<CancellationToken, Task> work)
    {
        lock (_guard)
        {
            ObjectDisposedException.ThrowIf(_going, this);
            var job = Task.Run(() =>
            {
                Beside.Value = true;
                return work(_stop.Token);
            });
            _jobs.RemoveAll(each => each.Work.IsCompleted);
            _jobs.Add((title, job));
            job.ContinueWith(failed => host.JobFailed(this, title, failed.Exception!.InnerException!), TaskContinuationOptions.OnlyOnFaulted);
            return job;
        }
    }

    /// <summary>Lets go of all it has: the jobs first, as they use the rest, then the newest things before the older ones.
    /// Every fault on the way is handed to <paramref name="failed"/>, and the rest still goes.</summary>
    public void Close(Action<string, Exception> failed)
    {
        Task[] jobs;
        _life.IsOver = true;
        lock (_guard)
        {
            _going = true;
            jobs = [.. _jobs.Select(job => job.Work)];
        }
        Try("stopping its work", _stop.Cancel);
        // How a job ends was said by itself, so only its end is waited for.
        if (!Task.WaitAll([.. jobs.Select(job => job.ContinueWith(static _ => { }, TaskScheduler.Default))], JobsMayTake))
            foreach (var (title, _) in _jobs.Where(job => !job.Work.IsCompleted))
                failed(title, new TimeoutException($"it did not stop within {JobsMayTake.TotalSeconds:0} seconds after it was cancelled"));
        while (TakeNewest() is { } thing) Try("letting go", thing.LetGo);
        Services.Clear();
        Used.Clear();
        _closed = true;

        void Try(string doing, Action act)
        {
            try { act(); }
            catch (Exception fault) { failed(doing, fault); }
        }
    }

    /// <summary>Has an object of the plugin's disposed with it, where it can be. One made for others, as a panel, is not held
    /// for that: they may have let go of it long before.</summary>
    public void DisposeWithIt(object made, bool madeForOthers)
    {
        PluginCalls.LivesWith(made, _life);
        if (made is not IDisposable thing) return;
        if (!madeForOthers) Own(thing);
        else
        {
            var held = new WeakReference<IDisposable>(thing);
            Own(() =>
            {
                if (held.TryGetTarget(out var still)) still.Dispose();
            });
        }
    }

    /// <summary>The program, for a plugin that is still on.</summary>
    private PluginHost Host
    {
        get
        {
            ObjectDisposedException.ThrowIf(_closed, this);
            return host;
        }
    }

    private Owned Keep(Action letGo)
    {
        var owned = new Owned(this, letGo);
        lock (_guard)
        {
            if (!_going)
            {
                _things.Add(owned);
                return owned;
            }
        }
        // Taken after the plugin went, by work that did not stop: it goes at once.
        letGo();
        return owned;
    }

    private Owned? TakeNewest()
    {
        lock (_guard)
        {
            if (_things.Count == 0) return null;
            var newest = _things[^1];
            _things.RemoveAt(_things.Count - 1);
            return newest;
        }
    }

    private sealed class Owned(PluginScope scope, Action letGo) : IDisposable
    {
        public Action LetGo => letGo;

        public void Dispose()
        {
            bool still;
            lock (scope._guard) still = scope._things.Remove(this);
            if (still) letGo();
        }
    }
}

/// <summary>A service that a plugin holds, and how it was made: by which rows, and by which plugins as they were then.</summary>
/// <param name="Service">What the plugin asked for; null where it was handed what one of its rows wraps.</param>
/// <param name="Wrapping">That row, where it was.</param>
internal sealed record ServiceUse(Type? Service, PluginRow? Wrapping, IReadOnlyList<PluginRow> Rows, IReadOnlyList<PluginScope> Givers);

/// <summary>One run of a plugin, from its start until it is switched off or started anew.</summary>
internal sealed class PluginLife
{
    public volatile bool IsOver;
}
