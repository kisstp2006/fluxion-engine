// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Numerics;
using System.Text.Json;

namespace Fluxion.Play;

/// <summary>A running game looked into and changed from here: what lives in its world, what each thing of it has, and how it fares. It is there beside every <see cref="IPlayedGame"/>, and joined once the game is far enough to say what it can.
/// <code>
/// var live = play.Live!;
/// live.RowsCame += rows => ShowRows(rows);
/// live.ThingCame += thing => ShowFields(thing);
/// live.Open(LiveGame.Top, 0, 200);
/// …
/// live.Pick([lamp.Id]);
/// var answer = await live.SetAsync(lamp.Id, "PointLight3D/intensity", "900");
/// if (answer.Wrong is { } why) Say(why);
/// </code>
/// The events come one at a time, from another thread. What is asked for before the game joined is asked of it as it does.</summary>
public sealed class LiveGame : IDisposable
{
    /// <summary>What the first things of the world hang from.</summary>
    public const ulong Top = 0;
    private const int BufferBytes = 1 << 16;

    private readonly NamedPipeServerStream _pipe;
    private readonly LiveTalk _talk;
    private readonly CancellationTokenSource _leaving = new();
    private readonly TaskCompletionSource<bool> _joined = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<int, TaskCompletionSource<LiveAnswer>> _asked = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<LiveWay>> _sought = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<LiveCode>> _given = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<LiveFiles>> _reread = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<string?>> _shown = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<LiveEye?>> _eyes = new();
    private readonly ConcurrentDictionary<string, Action<JsonElement>> _handlers = new(StringComparer.Ordinal);
    private int _lastAsked;

    internal LiveGame()
    {
        Pipe = LiveWire.PipePrefix + Guid.NewGuid().ToString("N");
        _pipe = new(Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, BufferBytes, BufferBytes);
        _talk = new(_pipe, Hear, Leave);
        _ = Task.Run(LetInAsync);
    }

    /// <summary>What the game finds this by.</summary>
    internal string Pipe { get; }

    /// <summary>Who the game is; null until it joined, and for one that was built without what tells of it, which never does.</summary>
    public LiveHello? Hello { get; private set; }
    public LiveState State { get; private set; } = LiveState.None;
    public LiveFigures Figures { get; private set; }
    public bool HasLeft { get; private set; }

    /// <summary>True once the game joined; false when it ended without.</summary>
    public Task<bool> Joined => _joined.Task;

    /// <summary>Whether the game can be asked for something: see <see cref="LiveHello.Can"/>.</summary>
    public bool Can(string what) => Hello?.Can.Contains(what) == true;

    /// <summary>It joined, its <see cref="State"/> is another, or it left.</summary>
    public event Action? Changed;
    public event Action<LiveFigures>? FiguresCame;
    public event Action<LiveRows>? RowsCame;
    public event Action<LiveFound>? FoundCame;
    public event Action<LiveThing>? ThingCame;
    /// <summary>The game gave its pointer a picture; null for the arrow again.</summary>
    public event Action<LiveCursor?>? CursorCame;
    /// <summary>Something was clicked on in its picture, or nothing: see <see cref="Steer"/>.</summary>
    public event Action<LiveClick>? Clicked;

    // ---- What is asked of it

    /// <summary>Whether <see cref="FiguresCame"/> is told, four times a second.</summary>
    public void WatchFigures(bool on) => _talk.Send(LiveWire.Watch, json => json.WriteBoolean("figures", on));

    /// <summary>Has a window of what hangs from a thing be told now, and again each time that it is another.</summary>
    /// <param name="parent">Its number; <see cref="Top"/> for what hangs from nothing.</param>
    /// <param name="from">The place of the first wanted among all of them.</param>
    /// <param name="count">0 has it be told no more.</param>
    public void Open(ulong parent, int from, int count) => _talk.Send(LiveWire.Open, json =>
    {
        json.WriteNumber("world", State.World);
        json.WriteNumber("parent", parent);
        json.WriteNumber("from", from);
        json.WriteNumber("count", count);
    });

    public void Close(ulong parent) => Open(parent, 0, 0);

    /// <summary>Has the game look for things by their names and by what they are made of, and tell them by <see cref="FoundCame"/>, also those that
    /// come later.</summary>
    /// <param name="text">Empty to look for nothing any more.</param>
    /// <param name="parts">Names of components that fit too, as where they are called otherwise in the person's language.</param>
    /// <param name="count">So many at most.</param>
    public void Find(string text, IReadOnlyCollection<string> parts, int count) => _talk.Send(LiveWire.Find, json =>
    {
        json.WriteString("text", text);
        json.WriteNumber("count", count);
        json.WriteStartArray("parts");
        foreach (var part in parts) json.WriteStringValue(part);
        json.WriteEndArray();
    });

    /// <summary>Says where a thing hangs, as to bring it into sight.</summary>
    public Task<LiveWay> WhereAsync(ulong id) => WhereAsync(json =>
    {
        json.WriteNumber("world", State.World);
        json.WriteNumber("id", id);
    });

    /// <summary>The same for a thing by what its scene calls it, whichever number it has in the world that runs.</summary>
    public Task<LiveWay> WhereAsync(Guid uuid) => WhereAsync(json => json.WriteString("uuid", uuid));

    private Task<LiveWay> WhereAsync(Action<Utf8JsonWriter> which) => Ask(_sought, LiveWire.Where, which, Nowhere);

    private static readonly LiveWay Nowhere = new(0, []);
    private static readonly LiveCode Untaken = new(false, 0, 0, 0, [], IsGone: true);
    private static readonly LiveFiles Unread = new(0, [], [], [], [], [], IsGone: true);

    /// <summary>Has the game go on in newer code of its own projects, before its next frame: its scripts, systems and components keep their values. To be
    /// asked of one that can <c>code</c>, and again only once this was answered.</summary>
    /// <param name="assemblies">The assembly of each project, those that others use before them, with their symbols beside them. What is as it runs is left
    /// as it is.</param>
    /// <returns>Once the game goes on. One that is halted in a debugger answers when it does.</returns>
    public Task<LiveCode> TakeCodeAsync(IReadOnlyList<string> assemblies) => Ask(_given, LiveWire.Code, json =>
    {
        json.WriteStartArray("files");
        foreach (var file in assemblies) json.WriteStringValue(file);
        json.WriteEndArray();
    }, Untaken);

    /// <summary>Has the game make again what it holds of files that are others by now, or came, or were moved: to be asked of one that can <c>files</c>.</summary>
    /// <param name="files">Each by its <c>res://</c> path, with its id, <c>uid://…</c>; null for one that has none.</param>
    /// <returns>Once all that was made of them is shown.</returns>
    public Task<LiveFiles> ReadAgainAsync(IReadOnlyCollection<(string Path, string? Id)> files) => Ask(_reread, LiveWire.Files, json =>
    {
        json.WriteStartArray("files");
        foreach (var (path, id) in files)
        {
            json.WriteStartObject();
            json.WriteString("path", path);
            if (id is not null) json.WriteString("id", id);
            json.WriteEndObject();
        }
        json.WriteEndArray();
    }, Unread);

    /// <summary>Has all that these things have be told by <see cref="ThingCame"/>, now and each time that something of it is another.</summary>
    /// <param name="own">Also what their scripts hold that no scene has.</param>
    public void Pick(IReadOnlyCollection<ulong> ids, bool own = false) => _talk.Send(LiveWire.Pick, json =>
    {
        json.WriteNumber("world", State.World);
        json.WriteStartArray("ids");
        foreach (var id in ids) json.WriteNumberValue(id);
        json.WriteEndArray();
        json.WriteBoolean("own", own);
    });

    /// <summary>Changes a thing of the running world, before its next frame.</summary>
    /// <param name="path">As in a scene's text: <c>name</c>, <c>PointLight3D</c>, <c>PointLight3D/color/r</c>, <c>scripts/0/Health</c>, <c>scripts/Game.Door</c>;
    /// the empty path is the thing itself.</param>
    /// <param name="json">The value as a scene has it; null takes away what is there: the thing, a part, or what a field has otherwise than the code
    /// gives it.</param>
    /// <returns>Once it was done or refused. A game that is halted in a debugger answers when it goes on, and one that ends refuses.</returns>
    public Task<LiveAnswer> SetAsync(ulong id, string path, string? json) => SetAsync(State.World, id, path, json);

    /// <param name="world">The world that the thing's number is of: in another it is refused.</param>
    public Task<LiveAnswer> SetAsync(int world, ulong id, string path, string? json) => Ask(_asked, LiveWire.Set, message =>
    {
        message.WriteNumber("world", world);
        message.WriteNumber("id", id);
        message.WriteString("path", path);
        if (json is null) return;
        message.WritePropertyName("value");
        message.WriteRawValue(json);
    }, Gone);

    private static readonly LiveAnswer Gone = new(null, null, null, IsGone: true);

    /// <summary>Asks for something that is answered by its number, and with <paramref name="refusal"/> by a game that has left.</summary>
    private Task<T> Ask<T>(ConcurrentDictionary<int, TaskCompletionSource<T>> waiting, string kind, Action<Utf8JsonWriter> members, T refusal)
    {
        var number = Interlocked.Increment(ref _lastAsked);
        var answer = waiting[number] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!HasLeft)
            _talk.Send(kind, message =>
            {
                message.WriteNumber("n", number);
                members(message);
            });
        // It may have left while that was sent.
        if (HasLeft) Refuse(waiting, refusal);
        return answer.Task;
    }

    // ---- Where it is shown

    private const string NobodyShown = "the game is gone";

    /// <summary>Has the game draw its frames into these textures from its next one on, with its window off the screen, and hear what is done to them: to be
    /// asked of one that can <c>pictures</c>. The same again with others where the size changes.</summary>
    /// <returns>Null once it draws into them; else why it does not, in English: it is then shown as before.</returns>
    public Task<string?> ShowInAsync(LivePictures pictures) => Ask(_shown, LiveWire.Pictures, json =>
    {
        json.WriteNumber("set", pictures.Set);
        json.WriteNumber("width", pictures.Width);
        json.WriteNumber("height", pictures.Height);
        json.WriteNumber("scale", pictures.Scale);
        json.WriteBoolean("focused", pictures.IsFocused);
        json.WriteStartArray("images");
        foreach (var image in pictures.Images) json.WriteNumberValue(image);
        json.WriteEndArray();
        json.WriteNumber("fence", pictures.Fence);
        json.WriteString("frames", pictures.Frames);
    }, NobodyShown);

    /// <summary>Has the game be in its own window, as it is where nobody shows it.</summary>
    public void ShowItself() => _talk.Send(LiveWire.Window);

    /// <summary>Has the game hear that files were dropped on its picture, at a place in the picture's pixels.</summary>
    public void Drop(IReadOnlyCollection<string> files, double x, double y) => _talk.Send(LiveWire.Drop, json =>
    {
        json.WriteStartArray("files");
        foreach (var file in files) json.WriteStringValue(file);
        json.WriteEndArray();
        json.WriteNumber("x", x);
        json.WriteNumber("y", y);
    });

    // ---- From where it is seen

    /// <summary>Tells the game by which keys its picture is steered while it is seen by a free camera, and clicked in while it is held still: to be told to one
    /// that can <c>camera</c>, once it joined and as often as they are others.</summary>
    public void Steer(LiveSteering steering) => _talk.Send(LiveWire.Steer, json =>
    {
        json.WriteStartArray("keys");
        foreach (var (does, key, held) in steering.Keys)
        {
            json.WriteStartObject();
            json.WriteString("does", does);
            json.WriteString("key", key);
            json.WriteNumber("held", held);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteNumber("accent", steering.Accent);
        if (steering.Title is { } title) json.WriteString("title", title);
    });

    /// <summary>Has the game's picture be seen by a camera that is steered by hand, beginning where the game's own stands, or by that again. The game goes
    /// on as it did, but for the mouse and the keys. What came of it <see cref="LiveState.Camera"/> says.</summary>
    public void FlyFreely(bool on) => _talk.Send(LiveWire.Free, json => json.WriteBoolean("on", on));

    /// <summary>Says from where the game's picture is seen now, whatever it is seen by; null for one that is seen from nowhere.</summary>
    public Task<LiveEye?> EyeAsync() => Ask(_eyes, LiveWire.Eye, static _ => { }, null);

    /// <summary>Whether the game stands still, as told <c>game.pause on</c>, at the end of a frame in which an error was logged.</summary>
    public void HoldAtFaults(bool on) => _talk.Send(LiveWire.Faults, json => json.WriteBoolean("on", on));

    // ---- What plugins say to each other

    /// <summary>Hears what a plugin in the game says by <c>Fluxion.Core.Diagnostics.Live</c>, from another thread; null hears it no more.</summary>
    /// <param name="name">With a dot, as <c>my-studio.waves</c>.</param>
    public void On(string name, Action<JsonElement>? hear)
    {
        if (hear is null) _handlers.TryRemove(name, out _);
        else _handlers[name] = hear;
    }

    /// <summary>Says something to a plugin in the game.</summary>
    public void Send(string name, Action<Utf8JsonWriter>? members = null)
    {
        if (!name.Contains('.')) throw new ArgumentException($"\"{name}\" has no dot: a name begins with that of the plugin, as in \"my-studio.waves\"", nameof(name));
        _talk.Send(name, members);
    }

    // ---- What it says

    private async Task LetInAsync()
    {
        try
        {
            await _pipe.WaitForConnectionAsync(_leaving.Token).ConfigureAwait(false);
        }
        catch (Exception closed) when (closed is OperationCanceledException or IOException or ObjectDisposedException)
        {
            Leave();
            return;
        }
        _talk.Begin("talk with the game");
    }

    private void Hear(string kind, JsonElement message)
    {
        switch (kind)
        {
            case LiveWire.Live:
                Hello = new(message.WholeOf("version"), message.WholeOf("process"), message.IsSet("debugger"), message.TextOf("backend"), TextsOf(message, "can").ToHashSet(StringComparer.Ordinal), message.ThingOf("card"));
                _joined.TrySetResult(true);
                Tell(Changed);
                return;
            case LiveWire.State:
                State = new(message.WholeOf("world"), [.. TextsOf(message, "scenes")], message.IsSet("held"), message.IsSet("paused"), message.NumberOf("speed", 1), message.IsSet("locked"), message.IsSet("debugger"),
                    CameraOf(message.TextOf("camera")), message.IsSet("flat"));
                Tell(Changed);
                return;
            case LiveWire.Figures:
                Figures = new(message.NumberOf("fps"), message.NumberOf("work"), message.NumberOf("longest"), (long)message.NumberOf("card"), (long)message.NumberOf("free"), (long)message.NumberOf("memory"), (long)message.NumberOf("things"));
                Tell(FiguresCame, Figures);
                return;
            case LiveWire.Rows:
                Tell(RowsCame, new(message.WholeOf("world"), message.ThingOf("parent"), message.WholeOf("from"), message.WholeOf("of"), RowsOf(message)));
                return;
            case LiveWire.Found:
                Tell(FoundCame, new(message.WholeOf("world"), message.TextOf("text") ?? "", message.IsSet("more"), message.IsSet("done"), RowsOf(message)));
                return;
            case LiveWire.Thing:
                Tell(ThingCame, new(message.WholeOf("world"), message.ThingOf("id"), JsonOrNone(message, "has"), JsonOrNone(message, "own")));
                return;
            case LiveWire.Did:
                if (_asked.TryRemove(message.WholeOf("n"), out var asked)) asked.TrySetResult(new(JsonOrNone(message, "was"), JsonOrNone(message, "now"), message.TextOf("wrong"), message.IsSet("gone")));
                return;
            case LiveWire.Took:
                if (_given.TryRemove(message.WholeOf("n"), out var given))
                    given.TrySetResult(new(message.IsSet("newer"), message.NumberOf("seconds"), message.WholeOf("objects"), message.WholeOf("components"), [.. TextsOf(message, "lost")], message.TextOf("wrong")));
                return;
            case LiveWire.Reread:
                if (_reread.TryRemove(message.WholeOf("n"), out var reread))
                    reread.TrySetResult(new(message.NumberOf("seconds"), [.. TextsOf(message, "read")], [.. TextsOf(message, "kept")], [.. TextsOf(message, "wrong")], [.. TextsOf(message, "loaded")], [.. TextsOf(message, "placed")]));
                return;
            case LiveWire.Shown:
                if (_shown.TryRemove(message.WholeOf("n"), out var shown)) shown.TrySetResult(message.TextOf("wrong"));
                return;
            case LiveWire.Cursor:
                Tell(CursorCame, CursorOf(message));
                return;
            case LiveWire.Clicked:
                Tell(Clicked, new(message.WholeOf("world"), [.. message.ListOf("things").Select(thing => thing.ValueKind == JsonValueKind.Number && thing.TryGetUInt64(out var id) ? id : 0).Where(id => id != 0)],
                    message.IsSet("adds"), message.IsSet("part"), message.IsSet("again")));
                return;
            case LiveWire.Seen:
                if (_eyes.TryRemove(message.WholeOf("n"), out var eye)) eye.TrySetResult(EyeOf(message));
                return;
            case LiveWire.Way:
                if (_sought.TryRemove(message.WholeOf("n"), out var sought)) sought.TrySetResult(new(message.WholeOf("world"), RowsOf(message)));
                return;
            default:
                if (_handlers.TryGetValue(kind, out var hear)) Tell(hear, message);
                return;
        }
    }

    private static LiveCursor? CursorOf(JsonElement message)
    {
        const int BytesOfPixel = 4;
        var (width, height) = (message.WholeOf("width"), message.WholeOf("height"));
        return width > 0 && height > 0 && message.TryGetProperty("pixels", out var text) && text.ValueKind == JsonValueKind.String && text.TryGetBytesFromBase64(out var pixels)
               && pixels.Length == (long)width * height * BytesOfPixel ? new(pixels, width, height, message.WholeOf("x"), message.WholeOf("y")) : null;
    }

    private static LiveCamera CameraOf(string? name) => name switch { LiveWire.OwnCamera => LiveCamera.Own, LiveWire.FreeCamera => LiveCamera.Free, _ => LiveCamera.None };

    private static LiveEye? EyeOf(JsonElement message)
    {
        float[] NumbersOf(string member) => [.. message.ListOf(member).Where(item => item.ValueKind == JsonValueKind.Number).Select(item => item.GetSingle())];
        return NumbersOf("place") is [var x, var y, var z] && NumbersOf("turn") is [var i, var j, var k, var w]
            ? new(message.IsSet("flat"), new(x, y, z), new(i, j, k, w), (float)message.NumberOf("angle"), (float)message.NumberOf("distance"), (float)message.NumberOf("height")) : null;
    }

    private static IEnumerable<string> TextsOf(JsonElement message, string member) => message.ListOf(member).Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!);

    private static string? JsonOrNone(JsonElement message, string member) => message.JsonOf(member) is { } json and not "null" ? json : null;

    private static IReadOnlyList<LiveRow> RowsOf(JsonElement message)
    {
        var kinds = new Dictionary<int, string>();
        if (message.TryGetProperty("kinds", out var known) && known.ValueKind == JsonValueKind.Object)
            foreach (var kind in known.EnumerateObject())
                if (int.TryParse(kind.Name, out var number) && kind.Value.ValueKind == JsonValueKind.String) kinds[number] = kind.Value.GetString()!;
        return [.. message.ListOf("rows").Select(row => new LiveRow(row.ThingOf("id"), Guid.TryParse(row.TextOf("uuid"), out var uuid) ? uuid : null, row.TextOf("name"),
            kinds.GetValueOrDefault(row.WholeOf("kind"), ""), row.WholeOf("children"), row.IsSet("off"), row.IsSet("scripted"), row.TextOf("of"), row.WholeOf("depth"), row.IsSet("passed"), row.WholeOf("at")))];
    }

    private void Tell(Action? listeners) => Tell(_ => listeners?.Invoke(), 0);

    /// <summary>What the game says is read whatever a listener does with it.</summary>
    private static void Tell<T>(Action<T>? listeners, T said)
    {
        try
        {
            listeners?.Invoke(said);
        }
        catch (Exception fault)
        {
            System.Diagnostics.Trace.TraceError($"A listener of a running game: {fault}");
        }
    }

    // ---- Its end

    private void Leave()
    {
        if (HasLeft) return;
        HasLeft = true;
        _joined.TrySetResult(false);
        Refuse(_asked, Gone);
        Refuse(_sought, Nowhere);
        Refuse(_given, Untaken);
        Refuse(_reread, Unread);
        Refuse(_shown, NobodyShown);
        Refuse(_eyes, null);
        Tell(Changed);
    }

    /// <summary>Nobody answers any more.</summary>
    private static void Refuse<T>(ConcurrentDictionary<int, TaskCompletionSource<T>> waiting, T refusal)
    {
        foreach (var number in waiting.Keys)
            if (waiting.TryRemove(number, out var asked)) asked.TrySetResult(refusal);
    }

    /// <summary>Lets go of the game, which then runs on as it would by itself.</summary>
    public void Dispose()
    {
        _leaving.Cancel();
        _talk.Dispose();
        _pipe.Dispose();
        Leave();
    }
}
