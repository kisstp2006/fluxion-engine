// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.Export;

/// <summary>Runs the game's own program for the export rather than for a player: what it says is told line by line, and it is ended when it does not do as asked.</summary>
internal static class ProgramRun
{
    /// <summary>How long a program may take to show that it does what its command line asks rather than plays: one that reads that in its own way would play on.</summary>
    private static readonly TimeSpan AnswersWithin = TimeSpan.FromMinutes(1);
    private const int LookEveryMilliseconds = 100;

    /// <summary>Has the program do something for the export and end: it is told what by an option with a folder, and makes the folder to say that it heard.</summary>
    /// <returns>What went wrong, or null.</returns>
    public static string? ForFolder(string program, string projectRoot, string workFolder, string option, string folder, IEnumerable<string> more, Action<string> said, CancellationToken stop)
    {
        var last = "";
        void Heard(string line)
        {
            // An error's first line says what it is, and those after it where.
            if (!line.StartsWith("   at ", StringComparison.Ordinal)) last = line.Trim();
            said(line.Trim());
        }
        var wrong = Run(program, ["--project", projectRoot, "--user", Path.Combine(workFolder, "user"), .. more, option, folder], projectRoot, option, () => Directory.Exists(folder), null, Heard, stop, out var code);
        return wrong ?? (code == 0 ? null : last);
    }

    /// <summary>Runs it until it ends.</summary>
    /// <param name="option">What it is to do, for the words about one that does not.</param>
    /// <param name="hasAnswered">Whether it has shown that it does.</param>
    /// <param name="longest">How long it may take in all; null for as long as it likes.</param>
    /// <param name="said">Told each line, of which no two come at once.</param>
    /// <returns>Why it did not run to its end, or null.</returns>
    public static string? Run(string program, IEnumerable<string> arguments, string folder, string option, Func<bool> hasAnswered, TimeSpan? longest, Action<string> said, CancellationToken stop, out int exitCode)
    {
        exitCode = -1;
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
        };
        try
        {
            using var game = Process.Start(start) ?? throw new IOException("it did not start");
            var saying = new Lock();
            void Heard(object _, DataReceivedEventArgs line)
            {
                if (string.IsNullOrWhiteSpace(line.Data)) return;
                lock (saying) said(line.Data);
            }
            // Both are read as they come, so that neither fills up and holds the program.
            game.OutputDataReceived += Heard;
            game.ErrorDataReceived += Heard;
            game.BeginOutputReadLine();
            game.BeginErrorReadLine();
            var began = Stopwatch.StartNew();
            while (!game.WaitForExit(LookEveryMilliseconds))
            {
                var isDeaf = began.Elapsed > AnswersWithin && !hasAnswered();
                var isLate = began.Elapsed > longest;
                if (!isDeaf && !isLate && !stop.IsCancellationRequested) continue;
                game.Kill(entireProcessTree: true);
                stop.ThrowIfCancellationRequested();
                return isDeaf ? $"the game's program does not take {option}: it gives its command line to GameApplicationOptions.FromArguments to do so"
                    : $"the game's program had not ended after {longest!.Value.TotalMinutes:0} minutes, and was ended";
            }
            game.WaitForExit();
            exitCode = game.ExitCode;
            return null;
        }
        catch (Exception wrong) when (wrong is System.ComponentModel.Win32Exception or IOException)
        {
            return wrong.Message;
        }
    }
}
