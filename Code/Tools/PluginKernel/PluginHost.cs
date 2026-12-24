// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Text.Json;

namespace Fluxion.Plugins.Kernel;

/// <summary>Runs the plugins a program is made of: finds and orders them, starts them, hands each what the others give,
/// and puts one that fails off without the rest. It belongs to the thread it was started on; only the work that plugins
/// run beside it comes from others.</summary>
public sealed class PluginHost : IDisposable
{
    /// <summary>What <see cref="JsonSerializer"/> remembers of the types it was used with, let go of. .NET does this itself
    /// for code changed while running; where it no longer has the method, a plugin's old code stays in memory.</summary>
    private static readonly MethodInfo? ForgetJsonTypes = typeof(JsonSerializer).Assembly.GetType("System.Text.Json.JsonSerializerOptionsUpdateHandler")
        ?.GetMethod("ClearCache", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, [typeof(Type[])]);

    /// <summary>How soon work beside the window that waits for a turn sees that it is to stop.</summary>
    private static readonly TimeSpan LooksUpEvery = TimeSpan.FromMilliseconds(20);

    private readonly PluginHostOptions _options;
    private readonly SynchronizationContext? _thread = SynchronizationContext.Current;
    private readonly List<FoundPlugin> _found;
    private readonly PluginScope _program;
    /// <summary>The plugins that are on, in the order they were started.</summary>
    private readonly List<PluginScope> _running = [];
    /// <summary>The code that stays until the program ends, for a plugin that is switched on again.</summary>
    private readonly Dictionary<string, PluginCode> _staying = [];
    private readonly List<WeakReference> _oldCode = [];
    private readonly Dictionary<string, PluginState> _broken = [];
    private readonly List<PluginProblem> _problems = [];
    private readonly List<(PluginRow Row, object Made)> _added = [];
    private readonly HashSet<string> _beingMade = [];
    private readonly HashSet<string> _again = [];
    private readonly Lock _turn = new();
    private PluginChoices _choices;
    private RowTable? _rows;
    private Words? _words;
    private int _depth;
    private bool _unsettled = true, _changed;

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

    public PluginOrder Order { get; private set; }

    /// <summary>What went wrong, the first first.</summary>
    public IReadOnlyList<PluginProblem> Problems
    {
        get
        {
            lock (_turn) return [.. _problems];
        }
    }

    /// <summary>The words of the plugins that are on, in the language asked for.</summary>
    public Words Words => InTurn(() =>
    {
        if (_words is not null) return _words;
        _words = Words.Of(Order, _options.Language, _options.UsersWords);
        foreach (var problem in _words.Problems) NoteOnce(problem.PluginId, problem.Doing, problem.Fault);
        return _words;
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

    public void SwitchOff(string id) => InTurn(() =>
    {
        _choices = _choices with { Off = new HashSet<string>(_choices.Off) { id } };
        return _unsettled = true;
    });

    /// <summary>Switches a plugin on, and tries one again that failed.</summary>
    public void SwitchOn(string id) => InTurn(() =>
    {
        _choices = _choices with { Off = new HashSet<string>(_choices.Off.Where(other => other != id)) };
        _broken.Remove(id);
        return _unsettled = true;
    });

    /// <summary>Reads a plugin's card again and starts it anew, and with it all that are built on it. One from source gets
    /// its newer code; an installed one keeps what is loaded of it until the program ends.</summary>
    public void Reload(string id) => InTurn(() =>
    {
        var at = _found.FindIndex(found => found.Id == id);
        if (at < 0) throw new ArgumentException($"there is no plugin {id}");
        _found[at] = PluginFinder.Read(_found[at].Place, _found[at].File);
        _again.Add(id);
        _broken.Remove(id);
        // What failed because of the older code may work with the newer.
        foreach (var card in _found.Select(found => found.Card).OfType<PluginCard>())
            if (_broken.ContainsKey(card.Id) && NeedsIt(card, id)) _broken.Remove(card.Id);
        return _unsettled = true;
    });

    public void Dispose() => InTurn(() =>
    {
        // Without a card nothing is on, and all of them go as if they were switched off.
        _found.Clear();
        _broken.Clear();
        _unsettled = true;
        Settle();
        _program.Close((doing, fault) => Note("", doing, fault));
        return 0;
    });

    // What the scopes hand on.

    internal IEnumerable<PluginRow> Rows(PluginScope asking, string kind) => InTurn(() => (PluginRow[])[.. Table.OfKind(kind)], asking);

    internal PluginRow? FindRow(PluginScope asking, string id) => InTurn(() => Table.Find(id), asking);

    internal object? Make(PluginScope asking, PluginRow row, Type wanted) =>
        InTurn(() => Table.Find(row.Card.Id) is { } found ? Built(found, wanted) : null, asking);

    internal object? Service(PluginScope asking, Type wanted, bool needed) => InTurn<object?>(() =>
    {
        var row = Giving(wanted);
        if (row is null) return needed ? throw new ServiceMissingException($"no plugin that is on gives {wanted.FullName}", null) : null;
        var made = Built(row, wanted);
        if (made is null) return needed ? throw new ServiceMissingException($"{row.PluginId} gives {wanted.FullName}, and failed at it", row.PluginId) : null;
        if (asking != _program) Uses(asking, wanted, null);
        return made;
    }, asking);

    internal void Add(PluginScope asking, PluginRow row, object made) => InTurn(() =>
    {
        if (_added.Any(added => added.Row.Card.Id == row.Card.Id) || Order.Started.Any(card => card.Rows.Any(other => other.Id == row.Card.Id)))
            throw new ArgumentException($"there is a row called {row.Card.Id} already");
        _added.Add((row, made));
        return RowsChanged();
    }, asking);

    internal void Remove(PluginScope asking, PluginRow row) => InTurn(() =>
    {
        _added.RemoveAll(added => added.Row == row);
        return RowsChanged();
    }, asking);

    internal void JobFailed(PluginScope scope, string title, Exception fault)
    {
        void Tell() => InTurn(() =>
        {
            // Work of a plugin that has gone meanwhile puts no newer one off.
            if (_running.Contains(scope)) Break(scope, title, fault);
            else Note(scope.PluginId, title, fault);
            return 0;
        });
        if (_thread is null) Tell();
        else _thread.Post(_ => Tell(), null);
    }

    /// <summary>Everything happens in a turn: one thread at a time, and what failed is only put off when the call from
    /// outside ends, as the plugin that failed, or one that asked it, may still be at work until then.</summary>
    /// <param name="asking">The plugin that asks. Its work beside the window does not wait for a turn once it is to stop,
    /// as the one whose turn it is may be waiting for that work to end.</param>
    private T InTurn<T>(Func<T> act, PluginScope? asking = null)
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
            if (_depth == 1)
            {
                Settle();
                (tell, _changed) = (_changed, false);
            }
            _depth--;
            _turn.Exit();
            if (tell) Changed?.Invoke();
        }
    }

    /// <summary>Brings what runs in line with what is to: closes what is off or was built on what is gone, and starts what
    /// is missing. A plugin that fails at it puts itself and those built on it off, so it is worked out once more.</summary>
    private void Settle()
    {
        while (_unsettled)
        {
            _unsettled = false;
            Order = Solve();
            RowsChanged();
            foreach (var scope in Outdated()) Close(scope);
            _again.Clear();
            foreach (var card in Order.Started) Running(card.Id);
        }
    }

    private PluginOrder Solve()
    {
        var faults = new Dictionary<string, PluginState>(_broken);
        foreach (var found in _found)
            if (found.Fault is { } fault && _found.Find(first => first.Id == found.Id) == found) faults.TryAdd(found.Id, fault);
        return PluginSolver.Solve([.. _found.Select(found => found.Card).OfType<PluginCard>()], _choices, faults);
    }

    private bool RowsChanged()
    {
        (_rows, _words) = (null, null);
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
            || scope.Used.Any(use => use.Givers.Any(outdated.Contains) || !RowsOf(use.Service, use.UpTo).SequenceEqual(use.Rows));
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
        if (_broken.ContainsKey(id)) return null;
        if (_running.Find(scope => scope.PluginId == id) is { } running) return running;
        if (!Order.BuiltOn.TryGetValue(id, out var under)) return null;
        PluginScope[] builtOn = [.. under.Select(Running).OfType<PluginScope>()];
        if (builtOn.Length < under.Count) return null;

        var card = Order.Started.First(card => card.Id == id);
        var scope = new PluginScope(this, card, builtOn, CodeOf(card, builtOn));
        _running.Add(scope);
        return card.Start is not { } start || Guard(scope, "starting", () =>
        {
            var plugin = (EditorPlugin)New(scope, ClassOf(scope, start), null);
            scope.DisposeWithIt(plugin, madeForOthers: false);
            plugin.Start(scope);
        }) ? scope : null;
    }

    private PluginCode? CodeOf(PluginCard card, PluginScope[] builtOn)
    {
        if (card.Dll is null) return null;
        PluginCode[] under = [.. builtOn.Select(scope => scope.Code).OfType<PluginCode>()];
        // Code that stays cannot use code that goes, so what is built on a plugin being written can go too.
        var reloadable = card.Place is { FromSource: true } || under.Any(code => code.IsCollectible);
        var code = !reloadable && _staying.TryGetValue(card.Id, out var staying) ? staying : new(card, reloadable);
        if (!reloadable) _staying[card.Id] = code;
        code.BuildOn(under);
        return code;
    }

    // Making what the rows are of.

    private RowTable Table
    {
        get
        {
            if (_rows is not null) return _rows;
            var on = Order.Started.Where(card => !_broken.ContainsKey(card.Id)).ToArray();
            _rows = new([.. on.SelectMany(card => card.Rows.Select(row => new PluginRow(card.Id, row))), .. _added.Select(added => added.Row)], on.SelectMany(card => card.Hides));
            foreach (var (row, why) in _rows.Refused) NoteOnce(row.PluginId, "adding " + row.Card.Id, new InvalidOperationException(why));
            return _rows;
        }
    }

    private PluginRow? Giving(Type wanted) => Table.OfKind(ServiceAttribute.Kind).FirstOrDefault(row =>
        Added(row) is { } added ? wanted.IsInstanceOfType(added) : row.Card.Values.GetValueOrDefault(ServiceAttribute.GivesValue) == wanted.FullName);

    private object? Added(PluginRow row) => _added.Find(added => added.Row == row).Made;

    /// <summary>The rows a service is made of, from the inside out.</summary>
    /// <param name="upTo">For what one of those that wrap it holds: the id of that one's row.</param>
    private IEnumerable<PluginRow> RowsOf(Type service, string? upTo) =>
        Giving(service) is { } row ? Table.RoundIt(row).Prepend(row).TakeWhile(each => each.Card.Id != upTo) : [];

    /// <summary>Writes down that a plugin holds a service, for it to be started again when that is made otherwise.</summary>
    private void Uses(PluginScope holder, Type service, string? upTo)
    {
        PluginRow[] rows = [.. RowsOf(service, upTo)];
        holder.Used.RemoveAll(use => use.Service == service && use.UpTo == upTo);
        holder.Used.Add(new(service, upTo, rows, [.. rows.Select(row => Running(row.PluginId)).OfType<PluginScope>().Where(giver => giver != _program && giver != holder)]));
    }

    /// <summary>What a row is of, with all round it that wraps it. One of those that fails is left out.</summary>
    private object? Built(PluginRow row, Type wanted)
    {
        var made = Part(row, wanted, null);
        if (made is null) return null;
        foreach (var round in Table.RoundIt(row)) made = Part(round, wanted, made) ?? made;
        return made;
    }

    /// <param name="inner">What it wraps, for a row that does.</param>
    private object? Part(PluginRow row, Type wanted, object? inner)
    {
        if (Added(row) is { } added) return wanted.IsInstanceOfType(added) ? added : null;
        // A row without a class is only data, as a theme.
        if (row.Card.Type.Length == 0 || Running(row.PluginId) is not { } scope) return null;
        var isService = row.Card.Kind == ServiceAttribute.Kind;
        if (isService && scope.Services.TryGetValue(row.Card.Id, out var shared)) return wanted.IsInstanceOfType(shared) ? shared : null;
        if (!_beingMade.Add(row.Card.Id)) throw new InvalidOperationException($"making {row.Card.Id} asks for {row.Card.Id} itself: {string.Join(", ", _beingMade)}");
        object? made = null;
        Guard(scope, "making " + row.Card.Id, () =>
        {
            var part = OfRow(scope, row.Card, wanted, inner);
            if (!wanted.IsInstanceOfType(part)) throw new InvalidCastException($"{row.Card.Type} is no {wanted.FullName}, or that of another copy of its DLL");
            scope.DisposeWithIt(part, madeForOthers: !isService);
            made = part;
        });
        _beingMade.Remove(row.Card.Id);
        if (!isService || made is null) return made;
        if (inner is not null) Uses(scope, wanted, row.Card.Id);
        return scope.Services[row.Card.Id] = made;
    }

    private object OfRow(PluginScope scope, RowCard row, Type wanted, object? inner)
    {
        if (scope.Code?.Find(row.Type) is { } type) return New(scope, type, inner);
        // A row on a method: its class, and after the last dot the method.
        var dot = row.Type.LastIndexOf('.');
        if (dot < 0 || !wanted.IsAssignableTo(typeof(Delegate))) throw NoClass(scope, row.Type);
        var (owner, name) = (row.Type[..dot], row.Type[(dot + 1)..]);
        var method = ClassOf(scope, owner).GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(owner, name);
        // A service is there once; any other class is made for the row.
        var service = scope.Card!.Rows.FirstOrDefault(other => other.Kind == ServiceAttribute.Kind && other.Type == owner);
        var target = method.IsStatic ? null : service is null ? New(scope, ClassOf(scope, owner), null) : Part(new(scope.PluginId, service), typeof(object), null);
        return method.CreateDelegate(wanted, target);
    }

    private static Type ClassOf(PluginScope scope, string name) => scope.Code?.Find(name) ?? throw NoClass(scope, name);

    private static TypeLoadException NoClass(PluginScope scope, string name) => new($"{scope.Card!.Dll ?? scope.PluginId} has no class {name}: its card may be older than it");

    /// <summary>A new object of a plugin's class, its constructor handed what it asks for: the plugin's context, what it
    /// wraps, or a service. A parameter with a default value does without a service that nobody gives.</summary>
    private object New(PluginScope scope, Type type, object? inner)
    {
        if (type.GetConstructors() is not [var constructor]) throw new MissingMethodException($"{type.FullName} is to have one public constructor, so that it is clear what it needs");
        var values = constructor.GetParameters().Select(parameter =>
        {
            var wanted = parameter.ParameterType;
            if (wanted == typeof(IEditorContext)) return scope;
            if (inner is not null && wanted.IsInstanceOfType(inner)) return inner;
            return Service(scope, wanted, needed: !parameter.HasDefaultValue);
        }).ToArray();
        return constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, values, null);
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
        // It only met what failed and was told before: its own, or that of a plugin it is built on. It then waits for that one,
        // or is started again without it.
        if (fault is ServiceMissingException { BrokenPlugin: { } broken } && (broken == scope.PluginId || StandsOn(scope, broken))) return;
        Note(scope.PluginId, doing, fault);
        _broken.TryAdd(scope.PluginId, fault is FileNotFoundException && PluginFinder.MissingFile(scope.Card!) is { } missing ? missing
            : new(PluginStatus.Broken, $"{scope.Card!.Title} failed at {doing}: {fault.Message}", []));
        _rows = null;
    }

    private static PluginScope? NotLoaded(PluginScope scope) =>
        scope.BuiltOn.FirstOrDefault(under => under.Code?.LoadFault is not null) ?? scope.BuiltOn.Select(NotLoaded).FirstOrDefault(under => under is not null);

    private static bool StandsOn(PluginScope scope, string id) => scope.BuiltOn.Any(under => under.PluginId == id || StandsOn(under, id));

    /// <summary>Whether a card asks for another plugin or one that stands in for it, straight or through others.</summary>
    private bool NeedsIt(PluginCard card, string id)
    {
        var passed = new HashSet<string>();
        bool Leads(PluginCard from) => passed.Add(from.Id) && from.Needs.Keys.Concat(from.WorksWith.Keys)
            .SelectMany(under => _found.Select(found => found.Card).OfType<PluginCard>().Where(card => card.Id == under || card.StandsInFor.ContainsKey(under)))
            .Any(under => under.Id == id || Leads(under));
        return Leads(card);
    }

    private void Note(string id, string doing, Exception fault)
    {
        var at = Find(id, doing, fault);
        if (at < 0) _problems.Add(new(id, doing, new PluginFaultException(fault), 1));
        else _problems[at] = _problems[at] with { Times = _problems[at].Times + 1 };
        _changed = true;
    }

    /// <summary>For what is worked out again and again, and is one fault all the same.</summary>
    private void NoteOnce(string id, string doing, Exception fault)
    {
        if (Find(id, doing, fault) < 0) Note(id, doing, fault);
    }

    private int Find(string id, string doing, Exception fault) => _problems.FindIndex(problem => problem.PluginId == id && problem.Doing == doing && problem.Fault.Message == fault.Message);
}
