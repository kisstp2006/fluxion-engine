// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Compression;

namespace Fluxion.Export;

/// <summary>The copy in one file for giving out, <c>Night Flight.zip</c> beside its folder. Unpacked it is one folder with the game's name.</summary>
internal sealed class CopyZip
{
    /// <summary>What says of a file that it is an earlier export's, and may be written over.</summary>
    private const string Mark = "Made by Fluxion: ", Extension = ".zip", Unfinished = ".part";

    private readonly string _mark, _inside;

    private CopyZip(string file, string game, string inside) => (File, _mark, _inside) = (file, Mark + game, inside);

    public string File { get; }

    /// <summary>The file beside <paramref name="folder"/>, which need not be there yet; one that is no earlier copy of <paramref name="game"/> is refused.</summary>
    public static CopyZip Beside(string folder, string game)
    {
        var zip = new CopyZip(folder + Extension, game, Path.GetFileName(folder));
        if (Directory.Exists(zip.File) || System.IO.File.Exists(zip.File) && !zip.IsOurs()) throw new ExportException($"{zip.File} is something else than a copy of {game}: name another folder");
        return zip;
    }

    private bool IsOurs()
    {
        try
        {
            using var read = ZipFile.OpenRead(File);
            return read.Comment == _mark;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Packs the files of the copy in <paramref name="root"/>. The file of before stays until the new one is whole.</summary>
    /// <param name="paths">From <paramref name="root"/>.</param>
    public void Write(string root, IReadOnlyList<string> paths, Action<int, string> progressed, CancellationToken stop)
    {
        var made = File + Unfinished;
        try
        {
            using (var zip = ZipFile.Open(made, ZipArchiveMode.Create))
            {
                zip.Comment = _mark;
                for (var at = 0; at < paths.Count; at++)
                {
                    stop.ThrowIfCancellationRequested();
                    progressed(at, paths[at]);
                    zip.CreateEntryFromFile(Path.Combine(root, paths[at]), _inside + "/" + paths[at], CompressionLevel.Optimal);
                }
            }
            System.IO.File.Move(made, File, overwrite: true);
        }
        finally
        {
            System.IO.File.Delete(made);
        }
    }
}
