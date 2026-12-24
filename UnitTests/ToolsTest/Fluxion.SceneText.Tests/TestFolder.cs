// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SceneText.Tests;

/// <summary>A folder for a test's files, gone when it is done.</summary>
sealed class TestFolder : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Fluxion scenes Égi út ");

    public string Make(string name) => _folder.CreateSubdirectory(name).FullName;

    public void Dispose() => _folder.Delete(recursive: true);
}
