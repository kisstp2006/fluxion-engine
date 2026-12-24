// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;

namespace Fluxion.Core.Diagnostics;

/// <summary>A console's stream that is written to as ever, and of which each whole line is told to somebody else too: but for the
/// log's lines, which have writers of their own.</summary>
internal sealed class ConsoleEcho(TextWriter own, Action<string> told) : TextWriter
{
    private readonly StringBuilder _line = new();

    /// <summary>The log writes its own lines to the console on this thread just now.</summary>
    [ThreadStatic] internal static bool IsOfLog;

    public override Encoding Encoding => own.Encoding;

    public override void Write(char value) => Write([value]);
    public override void Write(string? value) => Write(value.AsSpan());
    public override void Write(char[] buffer, int index, int count) => Write(buffer.AsSpan(index, count));

    public override void Write(ReadOnlySpan<char> text)
    {
        own.Write(text);
        if (IsOfLog) return;
        for (int end; (end = text.IndexOf('\n')) >= 0; text = text[(end + 1)..])
        {
            _line.Append(text[..end]);
            if (_line.Length > 0 && _line[^1] == '\r') _line.Length--;
            told(_line.ToString());
            _line.Clear();
        }
        _line.Append(text);
    }

    public override void Flush() => own.Flush();
}
