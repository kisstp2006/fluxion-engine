// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>The running world's tree for the editor: the windows of the lists that are unfolded there, and what is looked for. A list is told only when
/// it is another than the one told last.</summary>
internal sealed class LiveTree
{
    /// <summary>More rows than these of one list are not told at once: no panel shows as many.</summary>
    private const int MostRows = 1000;
    /// <summary>So many names are gone through in one step of a search.</summary>
    private const int NamesInStep = 256;

    /// <summary>A row as it was told.</summary>
    /// <param name="Kind">The table of the entity store it is in: all in it have the same components.</param>
    private readonly record struct Row(EntityId Id, string? Name, int Kind, int Children, bool IsOff, bool IsScripted, Uuid Uuid, string? InstanceOf, int Depth = 0, bool IsPassed = false, int At = 0);

    /// <summary>An unfolded list.</summary>
    private sealed class Window
    {
        public required EntityId Parent;
        public int From, Count;
        public readonly List<Row> Told = [];
        /// <summary>How many there were in all; -1 before it was told.</summary>
        public int ToldOf = -1;
    }

    /// <summary>A thing's children gone through, some at a time: there may be very many.</summary>
    private sealed class Family
    {
        public EntityId Parent;
        public readonly EntityId[] Some = new EntityId[NamesInStep];
        /// <summary>How many are in <see cref="Some"/>, which of them is next, and where the first of them is among all.</summary>
        public int Count, Next, From;
        /// <summary>Whether <see cref="Parent"/> is among the rows found.</summary>
        public bool IsTold;
    }

    private readonly LiveTalk _talk;
    private readonly List<Window> _windows = [];
    private readonly Dictionary<int, string> _kinds = [];
    private readonly List<Row> _now = [];
    private EntityId[] _ids = new EntityId[MostRows];
    private GameWorld? _world;
    private SceneKept? _kept;

    // ---- What is looked for
    private string _wanted = "";
    private readonly HashSet<string> _wantedParts = [];
    private int _wantedCount;
    private readonly Dictionary<int, bool> _fits = [];
    /// <summary>The families gone through now, from the top of the tree down to the last; more than these are kept to be used again.</summary>
    private readonly List<Family> _families = [];
    private int _depth;
    private readonly List<Row> _found = [], _toldFound = [];
    private bool _isFoundTold, _begins;

    public LiveTree(LiveTalk talk)
    {
        _talk = talk;
        Lists = new(LookAtLists(), TimeSpan.FromMilliseconds(100));
        Search = new(LookFor(), TimeSpan.FromSeconds(1));
    }

    /// <summary>The unfolded lists, and what is looked for, over and over.</summary>
    public LiveLook Lists { get; }
    public LiveLook Search { get; }

    /// <summary>Another world runs, or none: nothing of the one before is told any more.</summary>
    public void Follow(GameWorld? world)
    {
        // What was asked for before there was a world is asked of the first.
        if (_world is not null) _windows.Clear();
        (_world, _kept) = (world, null);
        Forget();
    }

    /// <summary>What components there are may be others, as after the game's code was changed.</summary>
    public void Forget()
    {
        _kinds.Clear();
        _fits.Clear();
        (_begins, _isFoundTold) = (true, false);
        Search.Soon();
    }

    /// <summary>Shows a window of what hangs from a thing; one without rows folds it.</summary>
    public void Open(JsonElement message)
    {
        if (message.WholeOf("world") is not 0 and var world && world != _world?.Number) return;
        var parent = new EntityId(message.ThingOf("parent"));
        var count = Math.Clamp(message.WholeOf("count"), 0, MostRows);
        var window = _windows.Find(each => each.Parent == parent);
        if (count == 0)
        {
            if (window is not null) _windows.Remove(window);
            return;
        }
        if (window is null) _windows.Add(window = new() { Parent = parent });
        // Asked for again it is told again.
        (window.From, window.Count, window.ToldOf) = (Math.Max(0, message.WholeOf("from")), count, -1);
        Lists.Soon();
    }

    public void Find(JsonElement message)
    {
        var (wanted, count) = (message.TextOf("text")?.Trim() ?? "", Math.Max(1, message.WholeOf("count", MostRows)));
        _wantedParts.Clear();
        foreach (var part in message.ListOf("parts"))
            if (part.ValueKind == JsonValueKind.String) _wantedParts.Add(part.GetString()!);
        (_wanted, _wantedCount) = (wanted, count);
        _fits.Clear();
        (_begins, _isFoundTold) = (true, false);
        Search.Soon();
    }

    // ---- Lists

    private IEnumerable<bool> LookAtLists()
    {
        while (true)
        {
            // By their places, as one may be folded or another unfolded between two steps.
            for (var at = 0; at < _windows.Count; at++)
            {
                if (_world is { } world) LookAt(world, _windows[at]);
                if (at + 1 < _windows.Count) yield return false;
            }
            yield return true;
        }
    }

    private void LookAt(GameWorld world, Window window)
    {
        var tree = world.Tree;
        // One that is gone is missing in the list it was in.
        if (!window.Parent.IsNone && !world.Entities.IsAlive(window.Parent)) return;
        var of = tree.ChildCountOf(window.Parent);
        var count = tree.CopyChildren(window.Parent, window.From, _ids.AsSpan(0, window.Count));
        _now.Clear();
        foreach (var id in _ids.AsSpan(0, count)) _now.Add(RowOf(world, id));
        if (window.ToldOf == of && AreSame(window.Told, _now)) return;
        window.ToldOf = of;
        window.Told.Clear();
        window.Told.AddRange(_now);
        Tell(window);
    }

    private void Tell(Window window) =>
        _talk.Send(LiveWire.Rows, json =>
        {
            json.WriteNumber("world", _world!.Number);
            json.WriteNumber("parent", window.Parent.Value);
            json.WriteNumber("from", window.From);
            json.WriteNumber("of", window.ToldOf);
            Write(json, window.Told);
        });

    private static bool AreSame(List<Row> one, List<Row> other) => CollectionsMarshal.AsSpan(one).SequenceEqual(CollectionsMarshal.AsSpan(other));

    private Row RowOf(GameWorld world, EntityId id, int depth = 0, bool isPassed = false)
    {
        var tree = world.Tree;
        if (_kept is null && world.TryGetModule<SceneKept>(out var kept)) _kept = kept;
        return new(id, tree.NameOf(id), KindOf(world, id), tree.ChildCountOf(id), !tree.IsEnabled(id), world.EntityOf(id).Scripts.Count > 0, tree.UuidOf(id), _kept?.InstanceOf(id), depth, isPassed);
    }

    /// <summary>The table a thing is in, whose components are looked up the first time it is met.</summary>
    private int KindOf(GameWorld world, EntityId id)
    {
        var kind = world.Entities.ArchetypeOf(id);
        if (!_kinds.ContainsKey(kind)) _kinds[kind] = string.Join(' ', SceneParts.On(world.EntityOf(id)));
        return kind;
    }

    private void Write(Utf8JsonWriter json, List<Row> rows)
    {
        json.WriteStartObject("kinds");
        foreach (var kind in rows.Select(row => row.Kind).Distinct()) json.WriteString(kind.ToString(System.Globalization.CultureInfo.InvariantCulture), _kinds.GetValueOrDefault(kind, ""));
        json.WriteEndObject();
        json.WriteStartArray("rows");
        foreach (var row in rows)
        {
            json.WriteStartObject();
            json.WriteNumber("id", row.Id.Value);
            json.WriteNumber("kind", row.Kind);
            if (row.Name is { } name) json.WriteString("name", name);
            if (!row.Uuid.IsNil) json.WriteString("uuid", row.Uuid.ToString());
            if (row.Children > 0) json.WriteNumber("children", row.Children);
            if (row.IsOff) json.WriteBoolean("off", true);
            if (row.IsScripted) json.WriteBoolean("scripted", true);
            if (row.InstanceOf is { } file) json.WriteString("of", file);
            if (row.Depth > 0) json.WriteNumber("depth", row.Depth);
            if (row.IsPassed) json.WriteBoolean("passed", true);
            if (row.At > 0) json.WriteNumber("at", row.At);
            json.WriteEndObject();
        }
        json.WriteEndArray();
    }

    /// <summary>Tells all from the top of the tree down to a thing, which is called by its number or by what its scene calls it.</summary>
    public void TellWay(JsonElement message)
    {
        var way = new List<Row>();
        if (_world is { } world)
        {
            var id = Uuid.TryParse(message.TextOf("uuid"), out var uuid) ? world.Tree.FindUuid(uuid) : message.WholeOf("world") == world.Number ? new EntityId(message.ThingOf("id")) : default;
            for (; !id.IsNone && world.Entities.IsAlive(id); id = world.Tree.ParentOf(id)) way.Add(RowOf(world, id) with { At = world.EntityOf(id).SiblingIndex });
            way.Reverse();
        }
        _talk.Send(LiveWire.Way, json =>
        {
            json.WriteNumber("n", message.WholeOf("n"));
            json.WriteNumber("world", _world?.Number ?? 0);
            Write(json, way);
        });
    }

    // ---- Looking for something

    /// <summary>Goes through the whole tree in its order, from the top, until as many are found as were asked for; then again after a while, as the
    /// game makes and removes things.</summary>
    private IEnumerable<bool> LookFor()
    {
        while (true)
        {
            if (_world is not { } world || _wanted.Length == 0)
            {
                yield return true;
                continue;
            }
            Begin(world);
            while (!_begins && GoOn(world)) yield return false;
            // Something else is looked for by now, or in another world.
            if (_begins && _world is not null)
            {
                yield return false;
                continue;
            }
            Tell(isDone: true);
            yield return true;
        }
    }

    private void Begin(GameWorld world)
    {
        (_begins, _depth) = (false, 0);
        _found.Clear();
        Enter(world, default);
    }

    /// <summary>What hangs from a thing comes next.</summary>
    private void Enter(GameWorld world, EntityId parent)
    {
        if (_depth == _families.Count) _families.Add(new());
        var family = _families[_depth++];
        (family.Parent, family.From, family.Next, family.IsTold) = (parent, 0, 0, false);
        family.Count = world.Tree.CopyChildren(parent, 0, family.Some);
    }

    /// <summary>The next of the last family; none at its end.</summary>
    private static EntityId Next(GameWorld world, Family family)
    {
        if (family.Next == family.Some.Length)
        {
            (family.From, family.Next) = (family.From + family.Count, 0);
            family.Count = world.Tree.CopyChildren(family.Parent, family.From, family.Some);
        }
        return family.Next < family.Count ? family.Some[family.Next++] : default;
    }

    /// <returns>False where all of the tree was gone through, or enough is found.</returns>
    private bool GoOn(GameWorld world)
    {
        var before = _found.Count;
        for (var left = NamesInStep; left > 0; left--)
        {
            if (_depth == 0 || _found.Count > _wantedCount) return false;
            var id = Next(world, _families[_depth - 1]);
            if (id.IsNone)
            {
                _depth--;
                continue;
            }
            if (!world.Entities.IsAlive(id)) continue;
            var isFound = Fits(world, id);
            if (isFound) Found(world, id);
            if (world.Tree.ChildCountOf(id) == 0) continue;
            Enter(world, id);
            _families[_depth - 1].IsTold = isFound;
        }
        // The first ones are shown while the rest is looked for; what is told anew is told once all of it is there.
        if (!_isFoundTold && _found.Count > before) Tell(isDone: false);
        return true;
    }

    private bool Fits(GameWorld world, EntityId id)
    {
        if (world.Tree.NameOf(id)?.Contains(_wanted, StringComparison.OrdinalIgnoreCase) == true) return true;
        var kind = KindOf(world, id);
        if (!_fits.TryGetValue(kind, out var fits))
            _fits[kind] = fits = _kinds[kind].Split(' ').Any(part => _wantedParts.Contains(part) || part.Contains(_wanted, StringComparison.OrdinalIgnoreCase));
        return fits || world.EntityOf(id).Scripts.Any(script => script.ScriptType.Name.Contains(_wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Adds one of the last family, behind what it hangs from.</summary>
    private void Found(GameWorld world, EntityId id)
    {
        for (var depth = 1; depth < _depth; depth++)
        {
            if (_families[depth].IsTold) continue;
            _families[depth].IsTold = true;
            _found.Add(RowOf(world, _families[depth].Parent, depth - 1, isPassed: true));
        }
        _found.Add(RowOf(world, id, _depth - 1));
    }

    private void Tell(bool isDone)
    {
        if (_isFoundTold && isDone && AreSame(_found, _toldFound)) return;
        if (isDone) _isFoundTold = true;
        _toldFound.Clear();
        _toldFound.AddRange(_found);
        var (wanted, hasMore) = (_wanted, _depth > 0);
        _talk.Send(LiveWire.Found, json =>
        {
            json.WriteNumber("world", _world!.Number);
            json.WriteString("text", wanted);
            json.WriteBoolean("more", hasMore);
            json.WriteBoolean("done", isDone);
            Write(json, _toldFound);
        });
    }
}
