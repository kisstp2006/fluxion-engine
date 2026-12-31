// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

/// <summary>The shaders a first start compiles together: all a renderer makes are among them, and the largest may draw
/// quickly compiled until they are there optimised.</summary>
static class StartingShaders
{
    public static void Names(Action<bool, string> check)
    {
        var (arrays, tables) = (ShaderLibrary3D.Whole(false, false).ToHashSet(), ShaderLibrary3D.Whole(true, true).ToHashSet());
        check(arrays.Contains("shade-array") && !arrays.Contains("shade") && tables.Contains("shade") && !tables.Contains("shade-array"),
            "starting: a device compiles the shaders that read pictures its own way, from an array or a table");
        check(!arrays.Contains("mesh-shade") && tables.Contains("mesh-shade"), "starting: the shaders of mesh shaders are compiled only where there are some");
        check(!tables.Contains("types") && arrays.Contains("cull-instances") && tables.Contains("cull-instances"), "starting: a file others include is not compiled alone");
    }

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var device = graphics.Device;
        var asked = new HashSet<string>();
        void Heard(Backend backend, ShaderLibrary3D.Variant variant)
        {
            lock (asked) asked.Add(variant.Name);
        }
        ShaderLibrary3D.Asked += Heard;
        using (var made = new SceneRenderer3D(graphics, new ResourceManager(files), path))
        {
            ShaderLibrary3D.Asked -= Heard;
            check(made.BegunForNothing.Count == 0, $"starting: of the compute pipelines begun beside each other the renderer makes every one (not {string.Join(", ", made.BegunForNothing)})");
        }
        var table = (device.Caps.Features & Features.Bindless) != 0;
        var missed = asked.Except(ShaderLibrary3D.Whole(table, path == GeometryPath3D.MeshShaders)).ToArray();
        check(asked.Count > 0 && missed.Length == 0, $"starting: every shader a renderer makes was compiled ahead ({asked.Count} asked for; not among them: {string.Join(", ", missed)})");

        var library = new ShaderLibrary3D(device);
        var (key, wanted) = ("a test's", new ShaderLibrary3D.Variant[] { new("hiz-reduce"), new("taa") });
        var compiled = library.Optimise(key, wanted);
        // The pool's threads are the game's: a frame that asks for one must not wait until a shader is compiled.
        var mostTaken = 0;
        while (!compiled.Done.IsCompleted)
        {
            ThreadPool.GetMaxThreads(out var all, out _);
            ThreadPool.GetAvailableThreads(out var free, out _);
            mostTaken = Math.Max(mostTaken, all - free);
        }
        check(mostTaken < 2, $"starting: shaders compiled beside the frames leave the thread pool to the game ({mostTaken} of its threads taken)");
        compiled.Usable.Wait();
        foreach (var (name, _, _, _) in wanted)
        {
            var (quick, _) = library.Create(name, optimization: HlslOptimization.FastCompile);
            check(!quick.IsNone, $"starting: {name} is there quickly compiled");
            device.Destroy(quick);
        }
        compiled.Done.Wait();
        check(ReferenceEquals(compiled, library.Optimise(key, wanted)), "starting: what is compiled for one renderer serves the others");

        // Beside the frames a driver refuses nothing the game's own device takes, or the frames would wait for it after all.
        if (DriverShaders3D.For(device) is null) return;
        var lit = path == GeometryPath3D.MeshShaders ? "mesh-shade" : table ? "shade" : "shade-array";
        ShaderLibrary3D.Variant[] large = [new(lit), new(table ? "transparent" : "transparent-array"), .. ToonRenderer3D.Shaders(ShaderLibrary3D.AllFeatures, table)];
        var drawn = large.Count(variant =>
        {
            var (shader, module) = library.Create(variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly);
            device.Destroy(shader);
            return module.Has(ShaderStage.Fragment);
        });
        ShaderLibrary3D.DriverHas.Clear();
        var taken = library.PrepareDriver(HlslOptimization.Full, large);
        check(taken == drawn, $"starting: the driver compiles all of the largest shaders beside the frames ({taken} of {drawn})");
        check(library.PrepareDriver(HlslOptimization.Full, large) == 0, "starting: and each once in a process");
    }
}
