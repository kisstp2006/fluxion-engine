// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Plugins.Scripting;

/// <summary>The assemblies of a game's own projects as its code was saved last, for a game that runs to go on in.</summary>
/// <param name="Files">Those that others use come before them; their symbols lie beside them. The files of other code lie in another folder.</param>
/// <param name="Changed">Where the code was written anew since the last that were given, one place for each file.</param>
public sealed record GameAssemblies(IReadOnlyList<string> Files, IReadOnlyList<CodePlace> Changed);

/// <summary>The code given to a game that runs. Each time it is in a folder of its own, so that the next compile overwrites nothing that is still read.</summary>
internal sealed partial class GameCode
{
    private const string LiveFolder = "live";
    /// <summary>The newest folders stay, as a game may be reading them.</summary>
    private const int FoldersKept = 2;

    private GameAssemblies? _given;
    private string _givenOf = "";

    /// <summary>The assemblies of the files as last looked at and compiled; null where only a build of the project itself makes them whole.</summary>
    public GameAssemblies? Assemblies()
    {
        if (NeedsMSBuild()) return null;
        // Where they were written is told once.
        if (_given is not null && _givenOf == Id) return _given = _given with { Changed = [] };
        var folder = NewFolder();
        var files = new List<string>();
        foreach (var project in _projects)
        {
            if (project.Compiler is not { } compiler) return null;
            var file = Path.Combine(folder, Path.GetFileName(compiler.OutputPath));
            File.Copy(compiler.OutputPath, file);
            if (Path.ChangeExtension(compiler.OutputPath, ".pdb") is var symbols && File.Exists(symbols)) File.Copy(symbols, Path.ChangeExtension(file, ".pdb"));
            files.Add(file);
        }
        _givenOf = Id;
        return _given = new(files, [.. _projects.SelectMany(project => project.Compiler!.TakeChanged()).Select(place => new CodePlace(Path.GetRelativePath(root, place.File).Replace(Path.DirectorySeparatorChar, '/'), place.Line))]);
    }

    private string NewFolder()
    {
        var all = Directory.CreateDirectory(Path.Combine(codeFolder, LiveFolder));
        var numbers = all.EnumerateDirectories().Select(folder => int.TryParse(folder.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0).Order().ToList();
        foreach (var old in numbers.SkipLast(FoldersKept - 1))
            try { Directory.Delete(FolderOf(old), recursive: true); }
            // Something looks at it: it goes the next time.
            catch (Exception held) when (held is IOException or UnauthorizedAccessException) { }
        return Directory.CreateDirectory(FolderOf(numbers.LastOrDefault() + 1)).FullName;

        string FolderOf(int number) => Path.Combine(all.FullName, number.ToString(CultureInfo.InvariantCulture));
    }
}
