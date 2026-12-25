// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The textures an effect works in, there only while the effect is on: made on another thread once it is wanted, the frames going
/// on without the effect until they are there, and let go of when it no longer is.</summary>
/// <param name="shapes">What they are made as, asked each time they are.</param>
internal sealed class WorkTextures(Device device, Func<(TextureDesc Desc, string Label)[]> shapes)
{
    private TexturesInMaking? _made, _making;
    /// <summary>Whether what is being made has another shape than is asked for by now.</summary>
    private bool _stale;

    public bool AreMade => _made is not null;

    public Texture this[int index] => _made is { } made ? made[index] : default;

    /// <summary>Has them there or on their way while <paramref name="wanted"/>, waited for if <paramref name="now"/>, and let go of when
    /// not. True where they came or went, and what binds them must take the new ones.</summary>
    public bool Hold(bool wanted, bool now)
    {
        if ((!wanted || _stale) && _making is { } unwanted)
        {
            // Let go of once it is made: nobody waits for it.
            if (!unwanted.Continue(now)) return LetGoUnless(wanted);
            unwanted.LetGo();
            (_making, _stale) = (null, false);
        }
        if (!wanted || _made is not null) return LetGoUnless(wanted);
        _making ??= new TexturesInMaking(device, shapes());
        if (!_making.Continue(now)) return false;
        (_made, _making) = (_making, null);
        return true;
    }

    /// <summary>Hands the made ones over, to be let go of by whoever takes them.</summary>
    public Texture[] TakeAway()
    {
        var taken = _made!.Made;
        _made = null;
        return taken;
    }

    private bool LetGoUnless(bool wanted)
    {
        if (wanted || _made is null) return false;
        _made.LetGo();
        _made = null;
        return true;
    }

    /// <summary>Their shapes changed with the picture's size: those there are made again at once, those on their way begun again.</summary>
    public void Reshape()
    {
        _stale = _making is not null;
        if (_made is null) return;
        _made.LetGo();
        _made = new TexturesInMaking(device, shapes());
        _made.Continue(now: true);
    }

    public void LetGo()
    {
        _made?.LetGo();
        _making?.LetGo();
        (_made, _making, _stale) = (null, null, false);
    }
}
