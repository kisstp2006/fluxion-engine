// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>What an effect takes of a frame and of the card's memory, it takes only while it is on.</summary>
static class OnlyWhileOn
{
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        ExposurePasses(graphics, files, path, check);
    }

    /// <summary>The meter runs where the exposure is metered, and local exposure's passes where it is on.</summary>
    private static void ExposurePasses(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        string[] passes = ["exposure histogram", "local exposure grid", "local exposure blur"];
        using var stage = Lighting.Lit(graphics, files, path, out _);
        foreach (var (name, exposure, wanted) in ((string, Exposure3D, bool[])[])
                 [("set by hand", Exposure3D.At(10), [false, false, false]), ("metered", new Exposure3D { Local = false }, [true, false, false]),
                  ("metered with local exposure", new Exposure3D(), [true, true, true]), ("set by hand with local exposure", Exposure3D.At(10) with { Local = true }, [false, true, true])])
        {
            stage.Camera.Get<Exposure3D>().Value = exposure;
            stage.Draw();
            var on = stage.Renderer.PassesOn.ToHashSet();
            for (var pass = 0; pass < passes.Length; pass++)
                check(on.Contains(passes[pass]) == wanted[pass], $"{path}: exposure {name}: the pass \"{passes[pass]}\" {(wanted[pass] ? "runs" : "does not run")}");
            check(on.Contains("adapt exposure"), $"{path}: exposure {name}: it is handed to the next frame");
        }
    }
}
