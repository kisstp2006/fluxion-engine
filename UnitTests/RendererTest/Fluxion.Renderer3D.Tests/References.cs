// SPDX-License-Identifier: MIT OR Apache-2.0

/// <summary>Where the tests keep what other programs drew for them (Cycles, MaterialX) and the shaders each group asked
/// for: FLUXION_TEST_REFERENCES, or Fluxion's folder in the system's folder for programs' local data. Every picture is
/// named by a key over everything that decides it, and none is written in place, so runs side by side share them; what
/// a run draws itself goes to its own folder.</summary>
static class References
{
    public static string Folder { get; } =
        Environment.GetEnvironmentVariable("FLUXION_TEST_REFERENCES") is { Length: > 0 } named
            ? named
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion", "TestReferences", "Renderer3D");
}
