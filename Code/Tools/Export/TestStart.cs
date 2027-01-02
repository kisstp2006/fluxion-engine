// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Export;

/// <summary>Starts a finished copy as its player will, from its own folder and with settings and saves of its own, and has it play a few frames with nothing to see
/// or hear. What a copy lacks that the project had shows here.</summary>
internal sealed class TestStart(string program, string workFolder, int frames)
{
    private const string Picture = "test.png", User = "test-user";
    /// <summary>More than the first start of a large game takes where nothing was made ahead.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    private readonly List<string> _faults = [];

    /// <summary>The errors it logged, or why it ended before its time.</summary>
    public IReadOnlyList<string> Faults => _faults;

    /// <summary>Plays the frames.</summary>
    /// <returns>A picture of the last of them; empty where it did not come so far.</returns>
    public string Run(CancellationToken stop)
    {
        var (picture, user) = (Path.Combine(workFolder, Picture), Path.Combine(workFolder, User));
        File.Delete(picture);
        // A player's first start finds no settings.
        if (Directory.Exists(user)) Directory.Delete(user, recursive: true);
        var (hasAnswered, last) = (false, "");
        void Heard(string line)
        {
            if (Read(line) is not var (level, text)) last = line.Trim();
            else
            {
                hasAnswered = true;
                if (level == LogLevel.Error && !_faults.Contains(text)) _faults.Add(text);
            }
        }
        string[] arguments = ["--user", user, "--supervised", "--unseen", "--frames", $"{frames}", "--capture", picture, "--console", "off", "--log", "off"];
        var wrong = ProgramRun.Run(program, arguments, Path.GetDirectoryName(program)!, "--supervised", () => hasAnswered, Longest, Heard, stop, out var code);
        if (wrong is not null) _faults.Add(wrong);
        else if (code != 0 && _faults.Count == 0) _faults.Add(last.Length > 0 ? last : $"the game's program ended with the code {code}");
        return File.Exists(picture) ? picture : "";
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
