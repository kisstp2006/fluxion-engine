// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Core.Graphics;

/// <summary>Tells a graphics card that stopped, taken out or with its driver made anew, from what else goes wrong. Who ends has no use for it any more, and
/// goes on without it.
/// <code>
/// try { LetGoOfAll(); }
/// catch (Exception failure) when (StoppedCard.IsWhy(failure)) { Log.Warning($"Closed without the graphics card: {failure.Message}"); }
/// </code></summary>
public static class StoppedCard
{
    /// <summary>How a device begins to tell why its card stopped (<see cref="Device.Diagnostics"/>). Unless it is watched, one of Direct3D's has no other sign
    /// of it: what is asked of the card has then failed, as for any other reason.</summary>
    private const string Told = "the graphics card stopped";

    /// <summary>Whether <paramref name="failure"/>, or what it came of, is that the card stopped.</summary>
    public static bool IsWhy(Exception? failure)
    {
        for (; failure is not null; failure = failure.InnerException)
            if (failure is RhiException refused && (refused.Result == Result.DeviceLost || refused.Diagnostics.StartsWith(Told, StringComparison.Ordinal))) return true;
        return false;
    }

    /// <summary>Whether the card of <paramref name="device"/> stopped, where that is known without asking anything of it: with Direct3D.</summary>
    public static bool IsOf(Device device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.Diagnostics.StartsWith(Told, StringComparison.Ordinal);
    }
}
