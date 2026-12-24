// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Id;

namespace Fluxion.Assets.Tests;

/// <summary>A project in a folder of its own, gone when the test is done.</summary>
sealed class TestProject : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Fluxion assets Égi út ");

    public TestProject()
    {
        Root = _folder.CreateSubdirectory("project").FullName;
        Kept = Path.Combine(_folder.FullName, "kept");
    }

    public string Root { get; }
    public string Kept { get; }

    public AssetIndex Open() => AssetIndex.Open(Root, Kept);

    /// <summary>An index that has looked at all there is.</summary>
    public AssetIndex Followed()
    {
        var index = Open();
        index.Follow(null);
        return index;
    }

    public string Whole(string path) => Path.Combine(Root, path);
    public bool Has(string path) => File.Exists(Whole(path));
    public string Text(string path) => File.ReadAllText(Whole(path));

    public void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Whole(path))!);
        File.WriteAllText(Whole(path), text);
    }

    /// <summary>Writes a file and gives it an id.</summary>
    public AssetId Add(string path, string text)
    {
        var id = new AssetId(Uuid.Random());
        Write(path, text);
        Write(path + ".uid", id + "\n");
        return id;
    }

    public void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Whole(to))!);
        if (Directory.Exists(Whole(from))) Directory.Move(Whole(from), Whole(to));
        else File.Move(Whole(from), Whole(to));
    }

    public void Copy(string from, string to) => File.Copy(Whole(from), Whole(to));
    public void Delete(string path) => File.Delete(Whole(path));

    public void Dispose() => _folder.Delete(recursive: true);
}
