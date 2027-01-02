// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Export;

/// <summary>Starts a finished copy as its player will, from its own folder and with settings and saves of its own, and has it play a few frames with nothing to see
/// or hear. What a copy lacks that the project had shows here.</summary>
internal sealed class TestStart(string program, string workFolder, int frames)
{
    private const string Picture = "test.png", User = "test-user";
    /// <summary>More than the first start of a large game takes where nothing was made ahead.</summary>
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    private readonly SupervisedGame _game = new(program, Longest);

    /// <summary>The errors it logged, or why it ended before its time.</summary>
    public IReadOnlyList<string> Faults => _game.Faults;

    /// <summary>Plays the frames.</summary>
    /// <returns>A picture of the last of them; empty where it did not come so far.</returns>
    public string Run(CancellationToken stop)
    {
        var (picture, user) = (Path.Combine(workFolder, Picture), Path.Combine(workFolder, User));
        File.Delete(picture);
        // A player's first start finds no settings.
        if (Directory.Exists(user)) Directory.Delete(user, recursive: true);
        _game.Run(Path.GetDirectoryName(program)!, ["--user", user, "--unseen", "--frames", $"{frames}", "--capture", picture], stop);
        return File.Exists(picture) ? picture : "";
    }
}
