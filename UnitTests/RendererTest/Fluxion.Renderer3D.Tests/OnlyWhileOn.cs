// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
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

    /// <summary>Everything that takes textures of its own, by name, and how a stage has it on.</summary>
    private static readonly (string Name, Action<Stage, Entity> TurnOn)[] Effects =
    [
        ("nothing", (_, _) => { }),
        ("temporal antialiasing", (stage, _) => stage.Camera.Get<Camera3D>().Value.Jitter = true),
        ("SMAA", (stage, _) => stage.Renderer.Antialiasing = Antialiasing3D.Smaa),
        ("glow", (_, environment) => environment.Get<Environment3D>().Value.Glow = true),
        ("depth of field", (stage, _) => stage.Camera.Add(new DepthOfField3D())),
        ("motion blur", (stage, _) => stage.Camera.Add(new MotionBlur3D())),
    ];

    /// <summary>What a stage takes of the graphics cards' memory with each effect on, beyond what is there without one.</summary>
    public static void Memory(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        const int Frames = 8, Megabyte = 1 << 20;
        // The first is only there to have the device's own things made.
        foreach (var (name, turnOn) in Effects.Prepend(Effects[0]))
        {
            var before = GraphicsMemory.Used();
            using var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: 1 / 60f);
            environment.Get<Environment3D>().Value.Glow = false;
            stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("grey", new Vector4(0.5f, 0.5f, 0.5f, 1)))), Vector3.Zero);
            turnOn(stage, environment);
            for (var frame = 0; frame < Frames; frame++) stage.Draw();
            Console.WriteLine($"effectmemory {name}: {(GraphicsMemory.Used() - before) / (double)Megabyte:F0} MB");
        }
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
