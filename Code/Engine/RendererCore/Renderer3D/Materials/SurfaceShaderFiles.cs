// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>Reads the project's surface shaders, <c>.shader3d</c>, on any thread: one that many materials name is read and checked once, and
/// they share it for as long as anything holds it.</summary>
public sealed class SurfaceShaderFiles
{
    private readonly GameFiles _files;
    private readonly SharedReads<string, SurfaceShader3D> _read;
    /// <summary>What each file was last. One that is read again and says the same is the same shader: a graph is written anew with each change, and its
    /// shader seldom is another.</summary>
    private readonly ConcurrentDictionary<string, WeakReference<SurfaceShader3D>> _last = new(StringComparer.Ordinal);

    public SurfaceShaderFiles(GameFiles files) => (_files, _read) = (files, new(Checked));

    /// <summary>The shader at <paramref name="path"/>; throws for a file that is not there. What keeps one from being drawn is said in the log,
    /// once, and stands in its <see cref="SurfaceShader3D.Problem"/>.</summary>
    public SurfaceShader3D Read(string path) => _read.Of(_files.Assets.PathOf(path) ?? path);

    /// <summary>Forgets what was read of a file that changed: who asks next has it read again.</summary>
    internal void Forget(string path) => _read.Forget(one => AssetDatabase.FileOf(one) == path);

    private SurfaceShader3D Checked(string path)
    {
        var text = Encoding.UTF8.GetString(_files.ReadBytes(path));
        if (_last.TryGetValue(path, out var last) && last.TryGetTarget(out var before) && before.Text == text) return before;
        var shader = SurfaceShader3D.Read(Path.GetFileNameWithoutExtension(path), text);
        if (shader.Problem is { } problem) Log.Error($"{path}:{problem}");
        _last[path] = new(shader);
        return shader;
    }
}

/// <summary>Reads a surface shader a material or a script names.</summary>
internal sealed class SurfaceShaderLoader(SurfaceShaderFiles shaders) : ResourceLoader<SurfaceShader3D, SurfaceShader3D>
{
    public override IReadOnlyList<string> Endings => [SurfaceShader3D.Extension];

    /// <summary>One in a graph too, <c>paint.mtlx#Red.shader3d</c>.</summary>
    public override bool Reloads(string part) => part.Length == 0 || part.EndsWith(SurfaceShader3D.Extension, StringComparison.OrdinalIgnoreCase);

    public override void Reloading(string path) => shaders.Forget(path);

    protected override SurfaceShader3D Decode(byte[] bytes, string path) => shaders.Read(path);

    protected override SurfaceShader3D Create(SurfaceShader3D decoded, string path) => decoded;
}
