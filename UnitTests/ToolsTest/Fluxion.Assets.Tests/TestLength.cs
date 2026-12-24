// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Assets.Tests;

static class TestLength
{
    /// <summary>Whether somebody has the time for all of it.</summary>
    public static bool IsLong { get; } = Environment.GetEnvironmentVariable("FLUXION_TEST_LONG") == "1";
}
