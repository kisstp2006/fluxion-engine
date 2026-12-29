// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Collections.Concurrent;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Play;

/// <summary>What a running game and the editor say to each other while it plays, over a pipe of its own beside that of the log. Each message is
/// one line of JSON whose kind is its member <c>is</c>; a kind or a member that one side does not know, it skips, and none is ever given another
/// meaning. Both sides are compiled with this file.
/// <code>
/// game > {"is":"live","version":1,"process":4711,"debugger":false,"backend":"D3D12","can":["tree","fields","figures"]}
/// edit > {"is":"open","parent":0,"from":0,"count":200}
/// game > {"is":"rows","world":1,"parent":0,"from":0,"of":3,"kinds":{"2":"Transform3D PointLight3D"},"rows":[{"id":4294967380,"name":"Lamp","kind":2}]}
/// edit > {"is":"set","n":17,"world":1,"id":4294967380,"path":"PointLight3D/intensity","value":900}
/// game > {"is":"did","n":17,"was":400,"now":900}
/// </code>
/// A thing is called by its number in the world, which is good for as long as the world it is told with. What a plugin says has a dot in its
/// kind, <c>my-studio.waves</c>; none of ours has one.</summary>
static class LiveWire
{
    public const int Version = 1;
    /// <summary>The variable that names the pipe to a game the editor starts.</summary>
    public const string Variable = "FLUXION_LIVE";
    /// <summary>The variable that has a game start unseen, as its picture is to be shown by who plays it: the LUID of the card that one draws on.</summary>
    public const string CardVariable = "FLUXION_LIVE_CARD";
    /// <summary>What a pipe's name begins with; the rest is of no meaning, and another for each game.</summary>
    public const string PipePrefix = "fluxion-live-";
    /// <summary>The member that says what a message is.</summary>
    public const string Kind = "is";
    /// <summary>What a game's picture is seen by, as its member <c>camera</c> says; without that there is nothing to fly about in.</summary>
    public const string OwnCamera = "own", FreeCamera = "free";
    /// <summary>What parts of a path are parted by, as in <c>PointLight3D/intensity</c>.</summary>
    public const char Within = '/';

    /// <summary>The kinds. Of the game: that it is there, how it stands, what hangs from a thing, what was found, what a picked thing has, the
    /// answer to a change, where a thing hangs, its figures, what became of newer code, of files it read again, whether it took the pictures it was given,
    /// the picture its pointer has, what was clicked on in its picture, and from where that is seen.</summary>
    public const string Live = "live", State = "state", Rows = "rows", Found = "found", Thing = "thing", Did = "did", Way = "way", Figures = "figures", Took = "took", Reread = "reread",
        Shown = "shown", Cursor = "cursor", Clicked = "clicked", Seen = "seen";
    /// <summary>Of the editor: which figures it wants, whether an error is to hold the game, the list below a thing, what it looks for, what is
    /// picked, a change, where a thing hangs, the game's newer code, files that are others by now, pictures to draw its frames into, that it is to be shown in
    /// its own window, files dropped on its picture, by which keys its picture is steered, whether it is seen by a camera that flies freely, and from where
    /// it is seen. What is said about the pictures many times a second goes through a pipe of its own. How the game runs it is told as by its console.</summary>
    public const string Watch = "watch", Faults = "hold-at-faults", Open = "open", Find = "find", Pick = "pick", Set = "set", Where = "where", Code = "code", Files = "files",
        Pictures = "pictures", Window = "window", Drop = "drop", Steer = "steer", Free = "free", Eye = "eye";

    public static string? TextOf(this JsonElement message, string member) =>
        message.TryGetProperty(member, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    public static bool IsSet(this JsonElement message, string member) => message.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.True;

    public static double NumberOf(this JsonElement message, string member, double usual = 0) =>
        message.TryGetProperty(member, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetDouble(out var value) ? value : usual;

    public static int WholeOf(this JsonElement message, string member, int usual = 0) =>
        message.TryGetProperty(member, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetInt32(out var value) ? value : usual;

    /// <summary>The number of a thing; nought for none.</summary>
    public static ulong ThingOf(this JsonElement message, string member) =>
        message.TryGetProperty(member, out var number) && number.ValueKind == JsonValueKind.Number && number.TryGetUInt64(out var value) ? value : 0;

    /// <summary>The items of a list; none where there is no such list.</summary>
    public static IEnumerable<JsonElement> ListOf(this JsonElement message, string member) =>
        message.TryGetProperty(member, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : [];

    /// <summary>The JSON of a member as it was written; null where there is none.</summary>
    public static string? JsonOf(this JsonElement message, string member) => message.TryGetProperty(member, out var value) ? value.GetRawText() : null;
}

/// <summary>One end of the pipe. It reads and writes on threads of its own, so that neither a frame of the game nor the editor's window ever waits
/// for the other side.</summary>
sealed class LiveTalk : IDisposable
{
    /// <summary>A longer line is passed over: a script may hold a long list, and no list is this long.</summary>
    internal const int LongestLine = 16 << 20;
    private const int UsualLine = 1 << 16;
    /// <summary>How much may wait to be written before the other side counts as too slow to be told more than it asked for.</summary>
    private const int MuchWaiting = 4 << 20;
    private static readonly JsonWriterOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly Stream _pipe;
    private readonly Action<string, JsonElement> _hear;
    private readonly Action _left;
    private readonly Action<string>? _complain;
    /// <summary>In arrays that are used again: a plugin may say something in each frame.</summary>
    private readonly BlockingCollection<(byte[] Text, int Length)> _sending = [];
    private readonly ArrayBufferWriter<byte> _text = new();
    private readonly Utf8JsonWriter _json;
    private long _waiting;
    private int _isOver;

    /// <param name="hear">Takes each message with its kind, one at a time, from the reading thread.</param>
    /// <param name="left">Called once, from there too, when the other side is gone or this one was let go of.</param>
    /// <param name="complain">Told what was passed over, for the log.</param>
    public LiveTalk(Stream pipe, Action<string, JsonElement> hear, Action left, Action<string>? complain = null)
    {
        (_pipe, _hear, _left, _complain) = (pipe, hear, left, complain);
        _json = new(_text, Relaxed);
    }

    /// <summary>Begins to read and write.</summary>
    /// <param name="name">What the threads are called in a debugger.</param>
    public void Begin(string name)
    {
        new Thread(WriteAll) { IsBackground = true, Name = name + ", writing" }.Start();
        new Thread(ReadAll) { IsBackground = true, Name = name + ", reading" }.Start();
    }

    /// <summary>More waits to be read than is worth adding to: what only shows how something is can wait until it is read.</summary>
    public bool IsBehind => Interlocked.Read(ref _waiting) > MuchWaiting;

    /// <summary>Sends a message, from any thread; it does not wait for it. One said after the end is lost.</summary>
    public void Send(string kind, Action<Utf8JsonWriter>? members = null)
    {
        (byte[] Text, int Length) line;
        lock (_json)
        {
            _text.ResetWrittenCount();
            _json.Reset();
            _json.WriteStartObject();
            _json.WriteString(LiveWire.Kind, kind);
            members?.Invoke(_json);
            _json.WriteEndObject();
            _json.Flush();
            _text.Write("\n"u8);
            line = (ArrayPool<byte>.Shared.Rent(_text.WrittenCount), _text.WrittenCount);
            _text.WrittenSpan.CopyTo(line.Text);
        }
        Interlocked.Add(ref _waiting, line.Length);
        try
        {
            _sending.Add(line);
        }
        catch (InvalidOperationException)
        {
            // The talk is over.
        }
    }

    private void WriteAll()
    {
        try
        {
            foreach (var (text, length) in _sending.GetConsumingEnumerable())
            {
                _pipe.Write(text, 0, length);
                ArrayPool<byte>.Shared.Return(text);
                Interlocked.Add(ref _waiting, -length);
            }
        }
        catch (Exception)
        {
            // The other side is gone, which the reading says.
        }
    }

    private void ReadAll()
    {
        try
        {
            var (held, used, isTooLong) = (new byte[UsualLine], 0, false);
            while (_pipe.Read(held, used, held.Length - used) is > 0 and var read)
            {
                var (start, looked) = (0, used);
                used += read;
                while (held.AsSpan(looked, used - looked).IndexOf((byte)'\n') is >= 0 and var end)
                {
                    end += looked;
                    if (!isTooLong) Hear(held.AsSpan(start..end));
                    isTooLong = false;
                    start = looked = end + 1;
                }
                if (start > 0)
                {
                    held.AsSpan(start, used - start).CopyTo(held);
                    used -= start;
                }
                if (used < held.Length) continue;
                if (held.Length < LongestLine) Array.Resize(ref held, held.Length * 2);
                else
                {
                    if (!isTooLong) _complain?.Invoke($"a message of more than {LongestLine >> 20} MB is passed over");
                    (used, isTooLong) = (0, true);
                }
            }
        }
        catch (Exception closed) when (closed is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException or AggregateException)
        {
            // As at its end.
        }
        Dispose();
        _left();
    }

    private void Hear(ReadOnlySpan<byte> line)
    {
        JsonElement message;
        try
        {
            message = JsonElement.Parse(line);
            if (message.ValueKind != JsonValueKind.Object || message.TextOf(LiveWire.Kind) is not { } kind) return;
            _hear(kind, message);
        }
        catch (JsonException)
        {
            _complain?.Invoke("a line that is no message is passed over");
        }
    }

    /// <summary>Ends the talk; what was not written yet is lost.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isOver, 1) != 0) return;
        _sending.CompleteAdding();
        _pipe.Dispose();
    }
}
