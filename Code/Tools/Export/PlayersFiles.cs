// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;

namespace Fluxion.Export;

/// <summary>Has some of a project's files be something else in the copy than they are in the project: what the game would make of them as it runs is made here,
/// once, and the copy goes without what makes it. The files keep their paths and ids. Given to <see cref="ExportOptions.Makers"/>.</summary>
public interface IPlayersFileMaker
{
    /// <summary>Whether it makes something of the file at a path from the project's folder.</summary>
    bool Takes(string path);

    /// <summary>What the copy has in the place of a file.</summary>
    /// <param name="game">What the game's program, as players will have it, says of itself.</param>
    /// <param name="faults">Given a line for each thing that is wrong with the file. The export ends with those of all files.</param>
    byte[] Make(string path, byte[] file, GameDescription game, ICollection<string> faults);
}

/// <summary>What the game's program for players says of itself: its plugins write it down (<see cref="Core.Plugins.GameService"/>), the program run once for that and
/// only when something of it is asked for.</summary>
public sealed class GameDescription
{
    private readonly Lazy<string> _folder;

    internal GameDescription(string program, string projectRoot, string workFolder, Action<string> said, CancellationToken stop) => _folder = new(() =>
    {
        var folder = Path.Combine(workFolder, "description");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        said("what the game says of itself");
        return ProgramRun.ForFolder(program, projectRoot, workFolder, GameApplicationOptions.DescribeOption, folder, [], said, stop) is { } problem
            ? throw new ExportException($"the game does not say what it is made of, which what is made for players needs: {problem}") : folder;
    });

    /// <summary>One that is written down already.</summary>
    internal GameDescription(string folder) => _folder = new(folder);

    /// <summary>What a plugin wrote into the file <paramref name="name"/>; null where the game has no such plugin.</summary>
    public string? Text(string name) => Path.Combine(_folder.Value, name) is var file && File.Exists(file) ? File.ReadAllText(file) : null;
}

/// <summary>The project's files as they go into the copy: as they are, or as one of the makers makes them.</summary>
internal sealed class PlayersFiles(IReadOnlyList<IPlayersFileMaker> makers, string root, string workFolder, GameDescription game, Action<string> said)
{
    private readonly HashSet<string> _made = new(StringComparer.Ordinal);
    private readonly List<string> _faults = [];

    /// <summary>What is wrong with any of the files.</summary>
    public IReadOnlyList<string> Faults => _faults;

    /// <summary>The folder with what was made, each under its path in the project: laid over the project it is what the players have. Null where nothing was.</summary>
    public string? Folder => _made.Count > 0 ? Path.Combine(workFolder, "players") : null;

    public bool IsMade(string path) => _made.Contains(path);

    public ExportFile Make(string path, CancellationToken stop)
    {
        var source = Path.Combine(root, path);
        if (makers.FirstOrDefault(maker => maker.Takes(path)) is not { } maker) return new ExportFile(path, source);
        stop.ThrowIfCancellationRequested();
        said(path);
        var file = File.ReadAllBytes(source);
        var made = maker.Make(path, file, game, _faults);
        if (ReferenceEquals(made, file)) return new ExportFile(path, source);
        // What an earlier export made of files that are gone does not stay.
        if (_made.Count == 0 && Path.Combine(workFolder, "players") is var older && Directory.Exists(older)) Directory.Delete(older, recursive: true);
        _made.Add(path);
        var kept = Path.Combine(Folder!, path);
        Directory.CreateDirectory(Path.GetDirectoryName(kept)!);
        File.WriteAllBytes(kept, made);
        return new ExportFile(path, null, made);
    }
}
