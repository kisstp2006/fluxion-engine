// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Export;

/// <summary>A game started to see whether it works, and what its log says against it.</summary>
/// <param name="longest">After which it is ended.</param>
internal sealed class SupervisedGame(string program, TimeSpan longest)
{
    private const string Supervised = "--supervised";
    private readonly List<string> _faults = [], _warnings = [];

    /// <summary>The errors it logged, or why it ended before its time.</summary>
    public IReadOnlyList<string> Faults => _faults;
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>Has it run to its end, without a console and a log of its own.</summary>
    /// <param name="folder">What it is started in.</param>
    public void Run(string folder, IEnumerable<string> arguments, CancellationToken stop)
    {
        var (hasAnswered, last) = (false, "");
        void Heard(string line)
        {
            if (Read(line) is not var (level, text)) last = line.Trim();
            else
            {
                hasAnswered = true;
                if ((level == LogLevel.Error ? _faults : level == LogLevel.Warning ? _warnings : null) is { } said && !said.Contains(text)) said.Add(text);
            }
        }
        var wrong = ProgramRun.Run(program, [Supervised, "--console", "off", "--log", "off", .. arguments], folder, Supervised, () => hasAnswered, longest, Heard, stop, out var code);
        if (wrong is not null) _faults.Add(wrong);
        else if (code != 0 && _faults.Count == 0) _faults.Add(last.Length > 0 ? last : $"the game's program ended with the code {code}");
    }

    /// <summary>An entry of the log of a supervised game (<see cref="JsonLogWriter"/>); null for a line that is none.</summary>
    private static (LogLevel Level, string Text)? Read(string line)
    {
        if (!line.StartsWith('{')) return null;
        try
        {
            using var read = JsonDocument.Parse(line);
            return read.RootElement.TryGetProperty("log", out var level) && Enum.TryParse<LogLevel>(level.GetString(), out var known) ? (known, read.RootElement.GetProperty("text").GetString() ?? "") : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
