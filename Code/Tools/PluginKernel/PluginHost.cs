// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Text.Json;

namespace Fluxion.Plugins.Kernel;

/// <summary>Runs the plugins a program is made of: finds and orders them, starts them, hands each what the others give,
/// and puts one that fails off without the rest. It belongs to the thread it was started on; only the work that plugins
/// run beside it comes from others.</summary>
public sealed partial class PluginHost : IDisposable
{
    /// <summary>What <see cref="JsonSerializer"/> remembers of the types it was used with, let go of. .NET does this itself
    /// for code changed while running; where it no longer has the method, a plugin's old code stays in memory.</summary>
    private static readonly MethodInfo? ForgetJsonTypes = typeof(JsonSerializer).Assembly.GetType("System.Text.Json.JsonSerializerOptionsUpdateHandler")
        ?.GetMethod("ClearCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(Type[])]);

    /// <summary>How soon work beside the window that waits for a turn sees that it is to stop.</summary>
    private static readonly TimeSpan LooksUpEvery = TimeSpan.FromMilliseconds(20);

    private PluginHostOptions _options;
    /// <summary>The window's thread; without one, plugins are started and closed on any but that of their own work.</summary>
    private readonly SynchronizationContext? _window = SynchronizationContext.Current;
    private readonly int _windowThread = Environment.CurrentManagedThreadId;
    private readonly List<FoundPlugin> _found;
    private readonly PluginScope _program;
    /// <summary>The plugins that are on, in the order they were started.</summary>
    private readonly List<PluginScope> _running = [];
    /// <summary>The code that stays until the program ends, for a plugin that is switched on again.</summary>
    private readonly Dictionary<string, PluginCode> _staying = [];
    private readonly List<WeakReference> _oldCode = [];
    private readonly Dictionary<string, PluginState> _broken = [];
    /// <summary>The plugins that asked for a service nobody gives, and for which. They are tried again once somebody does.</summary>
    private readonly Dictionary<string, string> _lacking = [];
    private readonly List<PluginProblem> _problems = [];
    private readonly List<(PluginRow Row, object Made)> _added = [];
    private readonly HashSet<string> _beingMade = [];
    private readonly HashSet<string> _again = [];
    private readonly Lock _turn = new();
    /// <summary>For the problems alone: what is of a plugin may throw on any thread, whoever has the turn.</summary>
    private readonly Lock _noting = new();
    private PluginChoices _choices;
    /// <summary>Neither is ever changed, only put in place of another: whoever finds one there reads it without a turn.</summary>
    private volatile RowTable? _rows;
    private volatile Words? _words;
    private int _depth;
    private bool _unsettled = true, _changed, _handedOn;
    [ThreadStatic] private static bool _isTelling;

    private PluginHost(PluginHostOptions options)
    {
        (_options, _choices) = (options, options.Choices);
        _found = PluginFinder.Find(options);
        _program = new(this, null, [], null);
        Order = Solve();
    }

    /// <summary>Finds the plugins and starts them. It throws for no plugin: each one's state says how it fares.</summary>
    public static PluginHost Start(PluginHostOptions options)
    {
        var host = new PluginHost(options);
        host.InTurn(() => 0);
        return host;
    }

    /// <summary>Says which plugins would be on and why the others not, and runs nothing of them.</summary>
    public static PluginOrder Look(PluginHostOptions options) => new PluginHost(options).Order;

    /// <summary>Loads the DLLs of the plugins that are on beside the window, before anything in them is asked for: a DLL that is new on the computer is first
    /// looked over by the system, which takes long enough to be seen. Code that is being written is left out, as it may go again.</summary>
    public Task LoadAhead()
    {
        var staying = InTurn(() => (PluginCode[])[.. _running.Select(scope => scope.Code).OfType<PluginCode>().Where(code => !code.IsCollectible)]);
        return Task.Run(() =>
        {
            foreach (var dll in staying.Select(code => code.Dll).Concat(PluginCode.FilesOfProgram)) FirstLook.At(dll);
            foreach (var code in staying) code.LoadAhead();
        });
    }

    public PluginOrder Order { get; private set; }

    /// <summary>The places that plugins are looked for in now.</summary>
    public IReadOnlyList<PluginFolder> Folders => _options.Folders;
    /// <summary>Only the plugins that come with the program are started, whatever else there is.</summary>
    public bool OnlyOurs => _options.Choices.OnlyOurs;

    /// <summary>The cards of all plugins there are, on or off, as they can be read: a state may be of one that cannot.</summary>
    public IReadOnlyList<PluginCard> All => InTurn(() => (PluginCard[])[.. Cards.DistinctBy(card => card.Id)]);

    /// <summary>What went wrong, the first first, but for what went wrong in a plugin before it was switched off.</summary>
    public IReadOnlyList<PluginProblem> Problems
    {
        get
        {
            lock (_noting) return [.. _problems];
        }
    }

    /// <summary>The words of the plugins that are on, in the language asked for.</summary>
    public Words Words => _words ?? InTurn(() =>
    {
        if (_words is { } known) return known;
        var words = _words = Words.Of(Order, _options.Language, _options.UsersWords);
        foreach (var problem in words.Problems) NoteOnce(problem.PluginId, problem.Doing, problem.Fault);
        return words;
    });

    /// <summary>The program's own way to what the plugins give.</summary>
    public IEditorContext Context => _program;

    /// <summary>How many copies of plugins' older code something still holds in memory. It may take a while to be 0.</summary>
    public int OldCodeHeld
    {
        get
        {
            lock (_turn)
            {
                _oldCode.RemoveAll(code => !code.IsAlive);
                return _oldCode.Count;
            }
        }
    }

    /// <summary>After plugins came, went or failed, and rows with them: what was made of rows is to be made again.</summary>
    public event Action? Changed;

    /// <summary>Something that a plugin gave threw while it was used (<see cref="PluginCalls"/>). The plugin stays on. It is raised where it
    /// happened, on any thread, and each time.</summary>
    public event Action<PluginProblem>? Failed;

    /// <summary>Switches a plugin off. What went wrong in it before is over then.</summary>
    public void SwitchOff(string id) => InTurn(() =>
    {
        lock (_noting) _problems.RemoveAll(problem => problem.PluginId == id);
        _choices = _choices with { Off = new HashSet<string>(_choices.Off) { id } };
        return _unsettled = true;
    });

    /// <summary>Switches a plugin on, and tries one again that failed.</summary>
    public void SwitchOn(string id) => InTurn(() =>
    {
        _choices = _choices with { Off = new HashSet<string>(_choices.Off.Where(other => other != id)) };
        TryAgain(id);
        return _unsettled = true;
    });

    /// <summary>Whether a plugin that runs is closed when another one, or it itself, is switched, be it to be started again at once: it is built on that one, holds a
    /// service of it, or would have one of it in another's place.</summary>
    public bool IsClosedWith(string id, string switched) => InTurn(() =>
    {
        var gives = Cards.Where(card => card.Id == switched).SelectMany(card => card.Rows).Where(row => row.Kind == ServiceAttribute.Kind).Select(row => row.Gives).ToHashSet();
        var closed = new HashSet<string> { switched };
        var before = 0;
        while (closed.Count > before)
        {
            before = closed.Count;
            foreach (var scope in _running)
                if (scope.BuiltOn.Any(under => closed.Contains(under.PluginId)) || scope.Used.Any(use => gives.Contains(use.Service?.ToString()) || use.Givers.Any(giver => closed.Contains(giver.PluginId))))
                    closed.Add(scope.PluginId);
        }
        return closed.Contains(id) && _running.Exists(scope => scope.PluginId == id);
    });

    /// <summary>Reads a plugin's card again and starts it anew, and with it all that are built on it. One from source gets
    /// its newer code; an installed one keeps what is loaded of it until the program ends.</summary>
    public void Reload(string id) => InTurn(() =>
    {
        var at = _found.FindIndex(found => found.Id == id);
        if (at < 0) throw new ArgumentException($"there is no plugin {id}");
        // While a build writes the card it cannot be read, and the plugin is still the same one.
        _found[at] = PluginFinder.Read(_found[at].Place, _found[at].File, knownId: id);
        _again.Add(id);
        TryAgain(id);
        // What failed because of the older code may work with the newer.
        foreach (var card in Cards)
            if (_broken.ContainsKey(card.Id) && NeedsIt(card, id)) _broken.Remove(card.Id);
        return _unsettled = true;
    });

    /// <summary>Reads anew what lies in one of the places, as after a build into it: the plugin there is started with its newer code, whatever it is called now.</summary>
    public void Renew(PluginFolder place) => InTurn(() =>
    {
        string[] known = [.. _found.Where(found => found.Place == place).Select(found => found.Id)];
        foreach (var id in known) Reload(id);
        if (known.Length == 0) LookIn(Folders);
        return 0;
    });

    /// <summary>Looks for plugins in other places than before, as a project with some of its own is opened or closed: those in places that are no longer named go, and those
    /// in new ones come. A plugin that stays is the one it was; <see cref="Reload"/> reads it again.</summary>
    public void LookIn(IReadOnlyList<PluginFolder> folders) => InTurn(() =>
    {
        var known = _found.ToDictionary(found => (found.Place, found.File));
        var before = Chosen();
        _options = _options with { Folders = folders };
        // What comes with the program is the same as long as it runs.
        FoundPlugin[] now = [.. folders.SelectMany(place => place.Ours && _found.Exists(found => found.Place == place) ? _found.Where(found => found.Place == place)
            : PluginFinder.Find(_options, place).Select(found => known.GetValueOrDefault((place, found.File), found)))];
        _found.Clear();
        _found.AddRange(now);
        var after = Chosen();
        foreach (var (id, file) in before)
        {
            if (after.GetValueOrDefault(id) == file) continue;
            // Another one is called the same, or none any more: what is known of it is not of that one.
            TryAgain(id);
            _staying.Remove(id);
            lock (_noting) _problems.RemoveAll(problem => problem.PluginId == id);
            if (after.ContainsKey(id)) _again.Add(id);
        }
        return _unsettled = true;

        Dictionary<string, string> Chosen() => _found.DistinctBy(found => found.Id).ToDictionary(found => found.Id, found => found.File);
    });

    public void Dispose() => InTurn(() =>
    {
        // Without a card nothing is on, and all of them go as if they were switched off.
        _found.Clear();
        _broken.Clear();
        _lacking.Clear();
        _unsettled = true;
        Settle();
        _program.Close((doing, fault) => Note("", doing, fault));
        return 0;
    });

    // What the scopes hand on.

    // Windows ask for both many times in each frame.
    internal IEnumerable<PluginRow> Rows(PluginScope asking, string kind) => _rows is { } rows ? rows.OfKind(kind) : InTurn(() => Table.OfKind(kind), asking);

    internal PluginRow? FindRow(PluginScope asking, string id) => _rows is { } rows ? rows.Find(id) : InTurn(() => Table.Find(id), asking);

    internal object? Make(PluginScope asking, PluginRow row, Type wanted) =>
        InTurn(() => Table.Find(row.Card.Id) is { } found ? Built(asking, found, wanted) : null, asking);

    internal object? Service(PluginScope asking, Type wanted, bool needed) => InTurn<object?>(() =>
    {
        // A plugin that asks for the class of a service of its own gets the one it made itself, whatever others put round it or in its place.
        if (!wanted.IsInterface && asking.Card?.Rows.FirstOrDefault(row => row.Kind == ServiceAttribute.Kind && row.Type == wanted.ToString()) is { } own)
            return Shared(new(asking.PluginId, own)) ?? (needed ? throw new ServiceMissingException(wanted.ToString()) : null);
        while (Giving(wanted) is { } row)
        {
            if (Outermost([row, .. Table.RoundIt(row)]) is { } made)
            {
                if (wanted.IsInstanceOfType(made))
                {
                    if (asking != _program && (needed || asking.IsMaking)) Uses(asking, wanted, null);
                    return made;
                }
                var unfit = new InvalidCastException($"{row.PluginId} gives {wanted}, but that of another copy of its DLL");
                if (needed) throw unfit;
                NoteOnce(asking.PluginId, "asking for a service", unfit);
                return null;
            }
            // One that failed gives nothing from now on. What it had replaced may.
            if (Giving(wanted) == row) break;
        }
        if (needed) throw new ServiceMissingException(wanted.ToString());
        // Its answer is kept where it is asked for while something is made, so it is to be asked again once somebody gives that.
        if (asking.IsMaking) Uses(asking, wanted, null);
        return null;
    }, asking);

    internal void Add(PluginScope asking, PluginRow row, object made) => InTurn(() =>
    {
        if (_added.Any(added => added.Row.Card.Id == row.Card.Id) || Order.Started.Any(card => card.Rows.Any(other => other.Id == row.Card.Id)))
            throw new ArgumentException($"there is a row called {row.Card.Id} already");
        _added.Add((row, made));
        // Somebody may do without it, or wait for it.
        _unsettled |= row.Card.Kind == ServiceAttribute.Kind;
        return RowsChanged();
    }, asking);

    internal void Remove(PluginScope asking, PluginRow row) => InTurn(() =>
    {
        _added.RemoveAll(added => added.Row == row);
        // Somebody may hold it.
        _unsettled |= row.Card.Kind == ServiceAttribute.Kind;
        return RowsChanged();
    }, asking);

    /// <summary>Does something of a plugin once all are started and the window is there, unless the plugin has gone by then. Where nobody
    /// gives what it asks for, the plugin waits, which its state says, and that is no fault.</summary>
    internal void DoLater(PluginScope scope, Action act) => Later(() =>
    {
        if (scope.IsGoing) return;
        try { act(); }
        catch (ServiceMissingException) { }
        catch (Exception fault) { Blame(scope.PluginId, "what it does after the start", fault); }
    });

    internal void JobFailed(PluginScope scope, string title, Exception fault)
    {
        Later(() => InTurn(() =>
        {
            // Work of a plugin that has gone meanwhile puts no newer one off.
            if (_running.Contains(scope)) Break(scope, title, fault);
            else Note(scope.PluginId, title, fault);
            return 0;
        }, onWindow: true));
    }

    /// <summary>Has something done on the window's thread; without a window, on one that no plugin's work is on.</summary>
    private void Later(Action act)
    {
        if (_window is not null)
        {
            _window.Post(_ => act(), null);
            return;
        }
        // Without this it would count as part of the work that hands it on.
        using var apart = ExecutionContext.SuppressFlow();
        Task.Run(act);
    }

    /// <summary>Everything happens in a turn: one thread at a time, and what failed is only put off when the call from
    /// outside ends, as the plugin that failed, or one that asked it, may still be at work until then. Work beside the
    /// window leaves that to the window's thread: what is closed is drawn there, and the work itself may be waited for.</summary>
    /// <param name="asking">The plugin that asks. Its work beside the window does not wait for a turn once it is to stop,
    /// as the one whose turn it is may be waiting for that work to end.</param>
    /// <param name="onWindow">It was brought to the window's thread, which some windows do not keep to one thread.</param>
    private T InTurn<T>(Func<T> act, PluginScope? asking = null, bool onWindow = false)
    {
        while (!_turn.TryEnter(LooksUpEvery)) asking?.Stopping.ThrowIfCancellationRequested();
        var tell = false;
        _depth++;
        try
        {
            return act();
        }
        finally
        {
            if (_depth == 1 && (_unsettled || _changed))
            {
                if (onWindow || (_window is null ? !PluginScope.IsBesideWindow : Environment.CurrentManagedThreadId == _windowThread))
                {
                    Settle();
                    (tell, _changed) = (_changed, false);
                }
                else if (!_handedOn)
                {
                    _handedOn = true;
                    Later(() => InTurn(() => _handedOn = false, onWindow: true));
                }
            }
            _depth--;
            _turn.Exit();
            if (tell) Changed.Tell();
        }
    }

    /// <summary>Brings what runs in line with what is to: closes what is off or was built on what is gone, and starts what
    /// is missing. A plugin that fails at it puts itself and those built on it off, so it is worked out once more.</summary>
    private void Settle()
    {
        while (_unsettled)
        {
            _unsettled = false;
            var before = Order.Started;
            Order = Solve();
            // Words stand in the folders of plugins: a row that is only added while running brings none.
            if (_again.Count > 0 || !before.SequenceEqual(Order.Started, ReferenceEqualityComparer.Instance)) _words = null;
            RowsChanged();
            foreach (var (id, _) in _lacking.Where(lack => IsGiven(lack.Value)).ToArray())
                _unsettled = _lacking.Remove(id);
            if (_unsettled) continue;
            foreach (var scope in Outdated()) Close(scope);
            _again.Clear();
            foreach (var card in Order.Started) Running(card.Id);
        }
    }

    /// <summary>Does several things, as adding some rows, and sees once to all that they change.</summary>
    public void Together(Action act) => InTurn(() =>
    {
        act();
        return 0;
    });

    private PluginOrder Solve()
    {
        var faults = new Dictionary<string, PluginState>(_broken);
        foreach (var found in _found)
            if (found.Fault is { } fault && _found.Find(first => first.Id == found.Id) == found) faults.TryAdd(found.Id, fault);
        foreach (var (id, service) in _lacking)
        {
            // While the program ends, the cards go first.
            if (Cards.FirstOrDefault(card => card.Id == id) is not { } card) continue;
            var givers = Givers(service);
            var hint = givers.Length > 0 ? $" {string.Join(" or ", givers.Select(giver => giver.Title))} can give it." : "";
            faults.TryAdd(id, new(PluginStatus.Waiting, $"{card.Title} waits: it asks for {service}, which no plugin that is on gives.{hint}", [.. givers.Select(giver => giver.Id)]));
        }
        return PluginSolver.Solve([.. Cards], _choices, faults);
    }

    private IEnumerable<PluginCard> Cards => _found.Select(found => found.Card).OfType<PluginCard>();

    /// <summary>The plugins whose cards have a service, on or off.</summary>
    private PluginCard[] Givers(string service) =>
        [.. Cards.Where(card => card.Rows.Any(row => row.Kind == ServiceAttribute.Kind && row.Gives == service)).DistinctBy(card => card.Id)];

    private bool RowsChanged()
    {
        _rows = null;
        return _changed = true;
    }

    /// <summary>The plugins that cannot run on as they are, the last started first.</summary>
    private PluginScope[] Outdated()
    {
        var outdated = new HashSet<PluginScope>();
        int before;
        do
        {
            before = outdated.Count;
            foreach (var scope in _running)
                if (IsOutdated(scope)) outdated.Add(scope);
        }
        while (outdated.Count > before);
        return [.. _running.Where(outdated.Contains).Reverse()];

        bool IsOutdated(PluginScope scope) =>
            _again.Contains(scope.PluginId)
            || !Order.BuiltOn.TryGetValue(scope.PluginId, out var builtOn) || !builtOn.SequenceEqual(scope.BuiltOn.Select(under => under.PluginId))
            || scope.BuiltOn.Any(outdated.Contains)
            // It holds a service that is no longer made so, as another plugin replaces or wraps it now.
            || scope.Used.Any(use => use.Givers.Any(outdated.Contains) || !RowsOf(use.Service, use.Wrapping).SequenceEqual(use.Rows));
    }

    private void Close(PluginScope scope)
    {
        scope.Close((doing, fault) => Note(scope.PluginId, doing, fault));
        _running.Remove(scope);
        if (scope.Code is not { IsCollectible: true } code) return;
        ForgetJsonTypes?.Invoke(null, [null]);
        _oldCode.Add(new(code));
        code.LetGo();
    }

    /// <summary>A plugin that is to be on, started now if it is not yet: one started early may ask for something of a later
    /// one. Null where it is off or fails.</summary>
    private PluginScope? Running(string id)
    {
        if (id.Length == 0) return _program;
        if (IsPutOff(id)) return null;
        if (_running.Find(scope => scope.PluginId == id) is { } running) return running;
        if (!Order.BuiltOn.TryGetValue(id, out var under)) return null;
        PluginScope[] builtOn = [.. under.Select(Running).OfType<PluginScope>()];
        if (builtOn.Length < under.Count) return null;

        using var timed = _options.Timed?.Invoke(id);
        var card = Order.Started.First(card => card.Id == id);
        var scope = new PluginScope(this, card, builtOn, CodeOf(card, builtOn));
        _running.Add(scope);
        return card.Start is not { } start || Guard(scope, "starting", () => scope.Making(() =>
        {
            var plugin = (EditorPlugin)New(scope, ClassOf(scope, start), null, null);
            scope.DisposeWithIt(plugin, madeForOthers: false);
            plugin.Start(scope);
        })) ? scope : null;
    }

    private PluginCode? CodeOf(PluginCard card, PluginScope[] builtOn)
    {
        if (card.Dll is null) return null;
        PluginCode[] under = [.. builtOn.Select(scope => scope.Code).OfType<PluginCode>()];
        // Code that stays cannot use code that goes, so what is built on a plugin being written can go too.
        var reloadable = card.Place is { FromSource: true } || under.Any(code => code.IsCollectible);
        var code = !reloadable && _staying.TryGetValue(card.Id, out var staying) ? staying : new(card, reloadable) { Host = this };
        if (!reloadable) _staying[card.Id] = code;
        code.BuildOn(under);
        return code;
    }

    // Faults.

    /// <summary>Every call into a plugin goes through here: what it throws puts that plugin off and goes no further. False
    /// where it threw.</summary>
    private bool Guard(PluginScope scope, string doing, Action call)
    {
        try
        {
            call();
            return true;
        }
        catch (Exception fault)
        {
            Break(scope, doing, fault);
            return false;
        }
    }

    private void Break(PluginScope scope, string doing, Exception fault)
    {
        _unsettled = true;
        // Its code could not be loaded for want of another's.
        if (NotLoaded(scope) is { } under)
        {
            Break(under, "loading its DLL", under.Code!.LoadFault!);
            return;
        }
        // It is started again, or was never whole.
        _again.Add(scope.PluginId);
        _rows = null;
        // It did nothing wrong, so it waits for the service, whether that failed or was never there.
        if (fault is ServiceMissingException { Service: var service })
        {
            if (IsPutOff(scope.PluginId)) return;
            _lacking[scope.PluginId] = service;
            return;
        }
        Note(scope.PluginId, doing, fault);
        _broken.TryAdd(scope.PluginId, fault is FileNotFoundException && PluginFinder.MissingFile(scope.Card!) is { } missing ? missing
            : new(PluginStatus.Broken, $"{scope.Card!.Title} failed at {doing}: {new PluginFaultException(fault).Message}", []));
    }

    private bool IsPutOff(string id) => _broken.ContainsKey(id) || _lacking.ContainsKey(id);

    private void TryAgain(string id)
    {
        _broken.Remove(id);
        _lacking.Remove(id);
    }

    private static PluginScope? NotLoaded(PluginScope scope) =>
        scope.BuiltOn.FirstOrDefault(under => under.Code?.LoadFault is not null) ?? scope.BuiltOn.Select(NotLoaded).FirstOrDefault(under => under is not null);

    /// <summary>Whether a card asks for another plugin or one that stands in for it, straight or through others.</summary>
    private bool NeedsIt(PluginCard card, string id)
    {
        var passed = new HashSet<string>();
        bool Leads(PluginCard from) => passed.Add(from.Id) && from.Needs.Keys.Concat(from.WorksWith.Keys)
            .SelectMany(under => Cards.Where(card => card.Id == under || card.StandsInFor.ContainsKey(under)))
            .Any(under => under.Id == id || Leads(under));
        return Leads(card);
    }

    private void Note(string id, string doing, Exception fault) => Note(id, doing, fault, again: true);

    /// <summary>For what is worked out again and again, and is one fault all the same.</summary>
    private void NoteOnce(string id, string doing, Exception fault) => Note(id, doing, fault, again: false);

    private void Note(string id, string doing, Exception fault, bool again)
    {
        if (Noted(id, doing, fault, again) is not null) _changed = true;
    }

    /// <returns>Null where it was noted before and is not counted again.</returns>
    private PluginProblem? Noted(string id, string doing, Exception fault, bool again)
    {
        var told = new PluginFaultException(fault);
        lock (_noting)
        {
            var at = _problems.FindIndex(problem => problem.PluginId == id && problem.Doing == doing && problem.Fault.Message == told.Message);
            if (at < 0)
            {
                _problems.Add(new(id, doing, told, 1));
                return _problems[^1];
            }
            return again ? _problems[at] = _problems[at] with { Times = _problems[at].Times + 1 } : null;
        }
    }

    /// <summary>Notes what threw while it was used, and tells of it. Its plugin stays on: what else it gives may be well.</summary>
    internal void Blame(string id, string doing, Exception fault)
    {
        if (Noted(id, doing, fault, again: true) is not { } problem || _isTelling) return;
        // Who is told of it may throw too.
        _isTelling = true;
        try { Failed.Tell(problem); }
        catch (Exception own) { Noted("", "telling of a fault", own, again: true); }
        finally { _isTelling = false; }
    }
}
