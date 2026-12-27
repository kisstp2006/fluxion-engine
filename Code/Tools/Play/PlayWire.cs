// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Play;

/// <summary>What a game begun from an IDE asks of the editor that has its project open.</summary>
/// <param name="Process">The game's process.</param>
/// <param name="HasDebugger">Whether a debugger holds it, so that it may be silent for as long as somebody reads code.</param>
sealed partial record PlayHello(int Process, bool HasDebugger, PlayWish Wish);

/// <summary>What the editor has it start with; null is as the project says.</summary>
/// <param name="Scene"><c>res://levels/two.json</c>.</param>
/// <param name="Overlay">The whole path of a folder laid over the project's, with what is changed and not saved.</param>
/// <param name="At">Where the player begins, <c>X,Y[,Z[,TURN]]</c> with the turn in degrees.</param>
/// <param name="Live">The pipe by which the editor looks into the running game: see <see cref="LiveWire"/>.</param>
sealed partial record PlayWelcome(string? Scene = null, string? Overlay = null, string? At = null, string? Live = null);

/// <summary>What the game and the editor say to each other before the game starts, over a pipe named after the project's folder.
/// Each message is one line of JSON; what one side does not know, it skips. Both sides are compiled with this file.
/// <code>
/// game > {"hello":1,"process":4711,"debugger":true,"play":"scene"}
/// edit > {"door":1}
/// edit > {"welcome":1,"scene":"res://levels/two.json","overlay":"C:/…/unsaved","at":"3,0,-4,90","live":"…"}   or {"busy":1}
/// </code>
/// The door answers at once, so that a game waits for the rest only where an editor is at work on it. After the welcome the
/// game sends its log and the editor its commands, as with a game started <c>--supervised</c>.</summary>
static class PlayWire
{
    public const string Door = "{\"door\":1}", Busy = "{\"busy\":1}";
    private const int Version = 1, NameBytes = 8, LongestLine = 1 << 16;
    private const string OpenScene = "scene", FromHere = "here";
    private static readonly JsonWriterOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The pipe of a project, the same however its folder is written.</summary>
    public static string PipeOf(string projectFolder)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectFolder)).ToLowerInvariant();
        return "fluxion-play-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(folder)).AsSpan(0, NameBytes));
    }

    public static PlayWish WishOf(string? word) => word switch { OpenScene => PlayWish.OpenScene, FromHere => PlayWish.FromHere, _ => PlayWish.Project };

    public static string Write(PlayHello hello) => Write(json =>
    {
        json.WriteNumber("hello", Version);
        json.WriteNumber("process", hello.Process);
        json.WriteBoolean("debugger", hello.HasDebugger);
        if (hello.Wish != PlayWish.Project) json.WriteString("play", hello.Wish == PlayWish.OpenScene ? OpenScene : FromHere);
    });

    public static string Write(PlayWelcome welcome) => Write(json =>
    {
        json.WriteNumber("welcome", Version);
        if (welcome.Scene is { } scene) json.WriteString("scene", scene);
        if (welcome.Overlay is { } overlay) json.WriteString("overlay", overlay);
        if (welcome.At is { } at) json.WriteString("at", at);
        if (welcome.Live is { } live) json.WriteString("live", live);
    });

    private static string Write(Action<Utf8JsonWriter> members)
    {
        using var text = new MemoryStream();
        using (var json = new Utf8JsonWriter(text, Relaxed))
        {
            json.WriteStartObject();
            members(json);
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    /// <summary>Null where the line is no greeting.</summary>
    public static PlayHello? ReadHello(string? line) => Read(line, "hello", said =>
        new PlayHello(said.TryGetProperty("process", out var process) && process.ValueKind == JsonValueKind.Number && process.TryGetInt32(out var id) ? id : 0,
                      said.TryGetProperty("debugger", out var debugger) && debugger.ValueKind == JsonValueKind.True, WishOf(TextOf(said, "play"))));

    /// <summary>Null where the line is no welcome, as when the editor plays another game.</summary>
    public static PlayWelcome? ReadWelcome(string? line) => Read(line, "welcome", said => new PlayWelcome(TextOf(said, "scene"), TextOf(said, "overlay"), TextOf(said, "at"), TextOf(said, "live")));

    private static T? Read<T>(string? line, string kind, Func<JsonElement, T> read) where T : class
    {
        try
        {
            using var said = JsonDocument.Parse(line ?? "");
            return said.RootElement.ValueKind == JsonValueKind.Object && said.RootElement.TryGetProperty(kind, out _) ? read(said.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? TextOf(JsonElement said, string member) =>
        said.TryGetProperty(member, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    public static async Task SendAsync(Stream stream, string line, CancellationToken stop)
    {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"), stop).ConfigureAwait(false);
        await stream.FlushAsync(stop).ConfigureAwait(false);
    }

    /// <summary>One line and no byte after it, which is for whoever reads on. Null where the stream ends before the line does, or
    /// the line does not end.</summary>
    public static async Task<string?> ReadLineAsync(Stream stream, CancellationToken stop)
    {
        var (line, next) = (new List<byte>(), new byte[1]);
        while (line.Count < LongestLine)
        {
            if (await stream.ReadAsync(next, stop).ConfigureAwait(false) == 0) return null;
            if (next[0] == '\n') return Encoding.UTF8.GetString([.. line]);
            line.Add(next[0]);
        }
        return null;
    }
}

/// <summary>What of the project a game begun from an IDE is to start with.</summary>
#if FLUXION_PLAY
public
#endif
enum PlayWish : byte
{
    /// <summary>As the project says, with what is changed in the editor and not saved.</summary>
    Project,
    /// <summary>The scene that is open in the editor.</summary>
    OpenScene,
    /// <summary>That scene, with the player where the editor's view is.</summary>
    FromHere,
}
