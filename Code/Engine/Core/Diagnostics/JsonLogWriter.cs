// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Core.Diagnostics;

/// <summary>The log on the console for a program that reads it: one line of JSON an entry, so that its level is known and
/// a text of several lines stays whole.
/// <code>
/// {"log":"Warning","text":"no sound has the id uid://…","depth":0}
/// {"log":"Info","text":"it opens","depth":0,"about":{"name":"Door","id":4294967380,"world":1,"uuid":"6f0c…"}}
/// </code></summary>
/// <param name="output">Where it is written; the console by default.</param>
public sealed class JsonLogWriter(Stream? output = null) : LogWriter
{
    private static readonly JsonWriterOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly Stream _output = output ?? Console.OpenStandardOutput();
    private readonly MemoryStream _line = new();

    public override void Write(in LogEntry entry)
    {
        _line.SetLength(0);
        using (var json = new Utf8JsonWriter(_line, Relaxed))
        {
            json.WriteStartObject();
            json.WriteString("log", entry.Level.ToString());
            json.WriteString("text", entry.Text);
            json.WriteNumber("depth", entry.Depth);
            if (entry.About is { } thing)
            {
                json.WriteStartObject("about");
                json.WriteString("name", thing.Name);
                json.WriteNumber("id", thing.Id);
                json.WriteNumber("world", thing.World);
                if (thing.Uuid != default) json.WriteString("uuid", thing.Uuid.ToString());
                json.WriteEndObject();
            }
            json.WriteEndObject();
        }
        _line.Write("\n"u8);
        try
        {
            _output.Write(_line.GetBuffer(), 0, (int)_line.Length);
            _output.Flush();
        }
        catch (IOException)
        {
            // The program that read it is gone: the game goes on.
        }
    }

    public override void BeginGroup(string name, int depth) => Write(new LogEntry(LogLevel.Dev, name, depth));
}
