// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Renderer3D;

/// <summary>Lets go of a thing that is made of many where it does not come to its end, as a graphics card refuses a part of it or the work is
/// given up (<see cref="Core.Threading.WorkInTurns.GiveUp"/>): nobody else has it yet who could. What it is made of later is still missing then, and
/// letting go of it passes that over.
/// <code>
/// using var halfMade = new HalfMade(this);
/// _first = shaders.CreateCompute("first");
/// _second = shaders.CreateCompute("second");
/// halfMade.IsWhole();
/// </code></summary>
internal sealed class HalfMade(IDisposable made) : IDisposable
{
    private bool _isWhole;

    /// <summary>Said once it is all there, and who asked for it lets go of it.</summary>
    public void IsWhole() => _isWhole = true;

    public void Dispose()
    {
        if (!_isWhole) made.Dispose();
    }
}
