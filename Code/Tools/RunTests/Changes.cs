// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.RunTests;

/// <summary>The files changed since what was last pushed, committed or not, as git tells them.</summary>
static class Changes
{
    /// <summary>The changed files of the repository in <paramref name="folder"/>, whole paths; since
    /// <paramref name="commit"/>, or since its branch and the one it is pushed to parted.</summary>
    public static IEnumerable<string> In(string folder, string? commit = null)
    {
        commit ??= Git(folder, "merge-base", "HEAD", "@{upstream}").Trim();
        return Paths(folder, Git(folder, "diff", "--name-only", "--no-renames", commit) + Git(folder, "ls-files", "--others", "--exclude-standard"));
    }

    /// <summary>The files of the repository in <paramref name="folder"/> that <paramref name="patterns"/> name, those not
    /// added yet among them; git knows them without looking through the folders of what was built.</summary>
    public static IEnumerable<string> Files(string folder, params string[] patterns) =>
        Paths(folder, Git(folder, ["ls-files", "--cached", "--others", "--exclude-standard", "--", .. patterns])).Where(File.Exists);

    private static IEnumerable<string> Paths(string folder, string listed) =>
        listed.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(file => Projects.Slashed(Path.Combine(folder, file)));

    /// <summary>What git says to <paramref name="arguments"/> in <paramref name="folder"/>.</summary>
    private static string Git(string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo("git", ["-C", folder, "-c", "core.quotePath=false", .. arguments]) { RedirectStandardOutput = true, UseShellExecute = false };
        using var git = Process.Start(start)!;
        var said = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return git.ExitCode == 0 ? said : throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed in {folder}: name a commit with --since");
    }
}
