// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>Reads the project's surface shaders, <c>.shader3d</c>, on any thread: one that many materials name is read and checked once, and
/// they share it for as long as anything holds it.</summary>
public sealed class SurfaceShaderFiles(GameFiles files)
{
    private readonly SharedReads<string, SurfaceShader3D> _read = new(path => Checked(files.ReadBytes(path), path));

    /// <summary>The shader at <paramref name="path"/>; throws for a file that is not there. What keeps one from being drawn is said in the log,
    /// once, and stands in its <see cref="SurfaceShader3D.Problem"/>.</summary>
    public SurfaceShader3D Read(string path) => _read.Of(files.Assets.PathOf(path) ?? path);

    /// <summary>Forgets what was read of a file that changed: who asks next has it read again.</summary>
    internal void Forget(string path) => _read.Forget(one => one == path);

    private static SurfaceShader3D Checked(byte[] bytes, string path)
    {
        var shader = SurfaceShader3D.Read(Path.GetFileNameWithoutExtension(path), Encoding.UTF8.GetString(bytes));
        if (shader.Problem is { } problem) Log.Error($"{path}:{problem}");
        return shader;
    }
}

/// <summary>Reads a surface shader a material or a script names.</summary>
internal sealed class SurfaceShaderLoader(SurfaceShaderFiles shaders) : ResourceLoader<SurfaceShader3D, SurfaceShader3D>
{
    public override IReadOnlyList<string> Endings => [SurfaceShader3D.Extension];

    public override bool Reloads(string part) => part.Length == 0;

    public override void Reloading(string path) => shaders.Forget(path);

    protected override SurfaceShader3D Decode(byte[] bytes, string path) => shaders.Read(path);

    protected override SurfaceShader3D Create(SurfaceShader3D decoded, string path) => decoded;
}
