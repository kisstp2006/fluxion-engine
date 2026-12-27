// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>Shows a game's frames in the place of its window, as the editor that plays it does in a view of its own
/// (<see cref="GraphicsDevice.ShowInto"/>). Each frame is drawn straight into a picture of its own, which costs the game no copy.</summary>
public interface IFrameTaker
{
    /// <summary>The picture the next frame is drawn into: of the size the game was told (<see cref="Application.GameApplication.ShowElsewhere"/>), of
    /// <see cref="GraphicsDevice.ColorFormat"/>, and drawn into by nobody else meanwhile. None where none came free in the time it was waited for: that
    /// frame is not drawn.</summary>
    Texture Next();

    /// <summary>The frame is drawn into the picture that <see cref="Next"/> gave last, and may be shown.</summary>
    /// <param name="waits">Whether the game waits here until its frame is shown, as it would for the screen
    /// (<see cref="GraphicsDevice.WaitsForScreen"/>).</param>
    void Take(bool waits);
}
