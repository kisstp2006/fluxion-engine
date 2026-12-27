// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Resources;

/// <summary>What something made of one file, to be made of it again as the file is now, in the place of what it was: read on
/// a loading thread and exchanged on the game's, a bit each frame where it is much. Until then, and for good where any of it
/// throws, what was there stays.</summary>
public abstract class ReloadWork
{
    /// <summary>On a loading thread: reads and decodes, touching nothing that is drawn. Throws to leave all as it was.</summary>
    public abstract void Read();

    /// <summary>On the game's thread, again each frame until it says that it is done: takes what was read, for about as long as
    /// until the time <paramref name="until"/> (<see cref="System.Diagnostics.Stopwatch.GetTimestamp"/>).</summary>
    public abstract bool Take(long until);

    /// <summary>On the game's thread: gives back what was read or half taken, as it failed.</summary>
    public virtual void LetGo() { }
}

/// <summary>Something that keeps what it read from files by names of its own rather than by the resource manager's handles, as
/// the 2D pictures are kept: asked to read them again as they change. Given to
/// <see cref="ResourceManager.AddReloader"/>. All of it is called on the game's thread.</summary>
public interface IReloader
{
    /// <summary>The files it holds something of now, or looked for in vain, as <c>res://</c> paths; one may be there more than once. Of no others is it asked to
    /// read anything again.</summary>
    IEnumerable<string> Files { get; }

    /// <summary>The work that makes again what it holds of the file at <paramref name="path"/>; null where it holds nothing.</summary>
    ReloadWork? Reload(string path);
}
