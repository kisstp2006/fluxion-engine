// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Configuration;
using Fluxion.DebugDraw;
using DebugFont = Fluxion.DebugDraw.Font;

namespace Fluxion.Core.Diagnostics;

/// <summary>The errors the log says, shown in the game's window as red text on black while the developer console is
/// closed, so a problem is never missed: each for <see cref="ErrorDuration"/> seconds, the newest
/// <see cref="ErrorLines"/> lines of them. The <c>console.*</c> settings turn it off and change it.</summary>
public sealed class ErrorDisplay : LogWriter
{
    public static readonly BoolCVar ShowErrors = new("console.show_errors", true,
        "Whether errors are shown in the game's window while the console is closed.", CVarFlags.Save);
    public static readonly IntCVar ErrorLevel = new("console.error_level", 1,
        "The least important message shown: 1 errors, 2 also serious warnings, 3 also warnings.", CVarFlags.Save, 1, 3);
    public static readonly BoolCVar ErrorBackground = new("console.error_background", true,
        "Whether the errors are drawn on black.", CVarFlags.Save);
    public static readonly FloatCVar ErrorDuration = new("console.error_duration", 10,
        "How many seconds an error stays.", CVarFlags.Save, 1, 3600);
    public static readonly IntCVar ErrorLines = new("console.error_lines", 8,
        "How many lines of errors are shown at most.", CVarFlags.Save, 1, 64);

    private const int Kept = 64;
    private const float TextScale = 2, Margin = 8, Padding = 6;
    private static readonly Color ErrorColor = Color.Hex(0xFF5040), WarningColor = Color.Hex(0xFFD040), Backdrop = new(0, 0, 0, 0xE0);

    private readonly Lock _gate = new();
    private readonly Queue<(string Text, LogLevel Level, long Until)> _messages = new();
    private readonly List<(string Text, LogLevel Level)> _lines = [];

    /// <summary>The least important message shown.</summary>
    public static LogLevel MinimumLevel => (LogLevel)(Math.Clamp(ErrorLevel.Value, 1, 3) - 1);

    /// <summary>How many messages wait to expire.</summary>
    public int MessageCount
    {
        get
        {
            lock (_gate) return _messages.Count;
        }
    }

    public override void Write(in LogEntry entry)
    {
        if (entry.Level > MinimumLevel) return;
        var until = Stopwatch.GetTimestamp() + (long)(ErrorDuration.Value * Stopwatch.Frequency);
        lock (_gate)
        {
            _messages.Enqueue((entry.Text, entry.Level, until));
            while (_messages.Count > Kept) _messages.Dequeue();
        }
    }

    public void Clear()
    {
        lock (_gate) _messages.Clear();
    }

    /// <summary>Draws the messages not expired along the bottom of a <paramref name="width"/> by
    /// <paramref name="height"/> view; false when there were none.</summary>
    internal bool Draw(Pen screen, float width, float height)
    {
        if (!ShowErrors.Value) return false;
        var columns = Math.Max((int)((width - 2 * (Margin + Padding)) / (DebugFont.Advance * TextScale)), 1);
        var now = Stopwatch.GetTimestamp();
        _lines.Clear();
        lock (_gate)
        {
            while (_messages.TryPeek(out var oldest) && oldest.Until <= now) _messages.Dequeue();
            foreach (var (text, level, _) in _messages) Wrap(text, level, columns, _lines);
        }
        if (_lines.Count == 0) return false;
        var shown = Math.Min(_lines.Count, ErrorLines.Value);
        var lineHeight = DebugFont.LineHeight * TextScale;
        var top = height - Margin - 2 * Padding - shown * lineHeight;
        if (ErrorBackground.Value)
            screen.SolidQuad(new(Margin, top, 0), new(width - Margin, top, 0), new(width - Margin, height - Margin, 0), new(Margin, height - Margin, 0), Backdrop);
        var pen = screen.With(textScale: TextScale, textShadow: !ErrorBackground.Value);
        var y = top + Padding;
        for (var line = _lines.Count - shown; line < _lines.Count; line++, y += lineHeight)
            pen.Text(new(Margin + Padding, y, 0), _lines[line].Text, _lines[line].Level == LogLevel.Error ? ErrorColor : WarningColor);
        return true;
    }

    /// <summary>A message cut into lines of at most <paramref name="columns"/> characters: at its own line breaks,
    /// then between words, and inside a word only when it is longer than a line.</summary>
    internal static void Wrap(string text, LogLevel level, int columns, List<(string, LogLevel)> into)
    {
        foreach (var part in text.Split('\n'))
        {
            var line = part.TrimEnd('\r');
            while (line.Length > columns)
            {
                var space = line.LastIndexOf(' ', columns);
                var cut = space > 0 ? space : columns;
                into.Add((line[..cut], level));
                line = line[cut..].TrimStart(' ');
            }
            into.Add((line, level));
        }
    }
}
