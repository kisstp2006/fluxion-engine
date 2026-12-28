// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;

namespace Fluxion.Renderer3D;

/// <summary>The next of the renderers that share <paramref name="owner"/>'s things, made by <paramref name="make"/> a little each frame, as a single
/// frame would be held up by it for a quarter of a second: what draws a probe's faces, a camera's own picture or what a mirror shows.</summary>
internal sealed class NextRenderer3D(SceneRenderer3D owner, Func<SceneRenderer3D> make) : IDisposable
{
    private static readonly TimeSpan EachFrame = TimeSpan.FromMilliseconds(3);
    private WorkInTurns? _making;
    private SceneRenderer3D? _made;

    /// <summary>Goes on with making it, or to the end where nothing is held up by it, as before the first frame is seen.</summary>
    /// <returns>Whether it is there to be taken.</returns>
    public bool GoOn() => Make(owner.MakesNow);

    /// <summary>It, made to the end now where it is not there yet; what is gone on with after that is another.</summary>
    public SceneRenderer3D Take()
    {
        Make(isNow: true);
        var made = _made!;
        _made = null;
        return made;
    }

    private bool Make(bool isNow)
    {
        if (_made is not null) return true;
        if (_making is null && isNow)
        {
            _made = make();
            return true;
        }
        _making ??= new WorkInTurns(() => _made = make());
        if (!_making.Continue(isNow ? Timeout.InfiniteTimeSpan : EachFrame)) return false;
        _making.Dispose();
        _making = null;
        return true;
    }

    /// <summary>One half-made is made no further. What it shares with its owner it has only taken note of, so that the owner is as it was.</summary>
    public void Dispose()
    {
        _making?.GiveUp();
        _made?.Dispose();
        (_making, _made) = (null, null);
    }
}
