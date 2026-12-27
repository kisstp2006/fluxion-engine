// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Resources;

/// <summary>What becomes of the files that <see cref="ResourceManager.Reload"/> was told of, on the game's thread as it comes about: all of it is known once
/// it <see cref="IsDone"/>. A file that nothing is held of is in none of the lists.</summary>
public sealed class ReloadOutcome
{
    private readonly List<string> _read = [], _kept = [], _wrong = [];
    private int _left;

    public bool IsDone => _left == 0;

    /// <summary>The files of which all that was held was made again.</summary>
    public IReadOnlyList<string> Read => _read;

    /// <summary>The files of which something is held that is made only once, as a skeleton: it stays as it was until the game begins anew.</summary>
    public IReadOnlyList<string> Kept => _kept;

    /// <summary>The files that could not be read, or not made again in all that is held of them, which stays as it was. The log says why.</summary>
    public IReadOnlyList<string> Wrong => _wrong;

    /// <summary>One more thing to wait for.</summary>
    internal void Await() => _left++;

    internal void Arrived() => _left--;

    internal void WasRead(string file) => _read.Add(file);
    internal void WasKept(string file) => _kept.Add(file);
    internal void WentWrong(string file) => _wrong.Add(file);
}
