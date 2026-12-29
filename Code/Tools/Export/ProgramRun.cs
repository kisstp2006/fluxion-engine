// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.Export;

/// <summary>Has the game's own program do something for the export and end, rather than play: it is told what by an option with a folder, and makes the folder
/// to say that it heard.</summary>
internal sealed class ProgramRun(string program, string projectRoot, string workFolder, Action<string> said)
{
    /// <summary>How long a program may take to say, by making the folder, that it does what it is asked rather than plays: one that reads its
    /// command line in its own way would play on.</summary>
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromMinutes(1);
    private const int LookEveryMilliseconds = 100;

    /// <summary>What went wrong, or null.</summary>
    public string? Run(string option, string folder, IEnumerable<string> more, CancellationToken stop)
    {
        var start = new ProcessStartInfo(program, ["--project", projectRoot, "--user", Path.Combine(workFolder, "user"), .. more, option, folder])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = projectRoot,
        };
        try
        {
            using var game = Process.Start(start) ?? throw new IOException("it did not start");
            var last = "";
            // Both are read as they come, so that neither fills up and holds the program.
            game.OutputDataReceived += (_, line) => Heard(line.Data);
            game.ErrorDataReceived += (_, line) => Heard(line.Data);
            game.BeginOutputReadLine();
            game.BeginErrorReadLine();
            var began = Stopwatch.StartNew();
            while (!game.WaitForExit(LookEveryMilliseconds))
            {
                var isDeaf = began.Elapsed > AnswersWithin && !Directory.Exists(folder);
                if (!isDeaf && !stop.IsCancellationRequested) continue;
                game.Kill(entireProcessTree: true);
                stop.ThrowIfCancellationRequested();
                return $"the game's program does not take {option}: it gives its command line to GameApplicationOptions.FromArguments to do so";
            }
            game.WaitForExit();
            return game.ExitCode == 0 ? null : last;

            void Heard(string? line)
            {
                if (string.IsNullOrWhiteSpace(line)) return;
                // An error's first line says what it is, and those after it where.
                if (!line.StartsWith("   at ", StringComparison.Ordinal)) last = line.Trim();
                said(line.Trim());
            }
        }
        catch (Exception wrong) when (wrong is System.ComponentModel.Win32Exception or IOException)
        {
            return wrong.Message;
        }
    }
}
