// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using System.Text;
using Fluxion.Core.Threading;
using Fluxion.Rhi;
using Fluxion.ShaderCompiler;

namespace Fluxion.Renderer3D;

/// <summary>The 3D renderer's shaders, each a <c>.fxs</c> file embedded in this library, compiled for the device's
/// backend once each in the process, whichever renderer asks first: HLSL 5.0 for Direct3D 11, DXIL for Direct3D 12,
/// SPIR-V for Vulkan. A line <c>#include "types.fxs"</c> puts that embedded file in its place, once a shader. Direct3D 11
/// compiles HLSL as it makes each shader, slowly, and DXC takes a second or more over a large one; both keep what they
/// made in the device's shader cache, and <see cref="Prepare"/> compiles several ahead on every core;
/// <see cref="CompileAhead"/> does so before any device opens, for what <see cref="Asked"/> said an earlier run used.</summary>
internal sealed class ShaderLibrary3D(Device device)
{
    internal const string Prefix = "Fluxion.Renderer3D.";
    private const string IncludeMark = "#include \"";
    private const string FileEnd = ".fxs";
    /// <summary>The end of the name of a shader that reads its pictures from an array, where one without it reads a table,
    /// and how the line begins that opens a mesh shader's stage.</summary>
    private const string ReadsArray = "-array", MeshStage = "\nmesh(";
    /// <summary>The end of the name of a file only a custom surface shader checked alone is put together with.</summary>
    private const string ForChecking = "-check";
    private const string FeaturesFile = "features.fxs", SurfacesFile = "custom-surfaces.fxs", VertexFile = "custom-vertex.fxs";
    /// <summary>Every material extension: what features.fxs itself says.</summary>
    public const uint AllFeatures = uint.MaxValue;

    private static readonly ConcurrentDictionary<(Backend, string), CompiledShader> Compiled = new();

    public Backend Backend => device.Backend;

    /// <summary>A shader as <see cref="Create"/> is asked for it.</summary>
    public readonly record struct Variant(string Name, uint Features = AllFeatures, string? Surfaces = null, bool DepthOnly = false);

    /// <summary>How long shaders kept from an earlier run may take to be found; those that take longer are being compiled.</summary>
    private static readonly TimeSpan KeptWithin = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, Optimised> _optimised = [];

    /// <summary>Shaders so large that Direct3D 11's compiler takes minutes to optimise them. Where no earlier run kept
    /// them, <see cref="Usable"/> ends once each is there quickly compiled, which draws the same more slowly, and
    /// <see cref="Done"/> once each is there optimised; each after the driver has compiled them in its turn, so that the
    /// first frame drawn with them does not stand still (<see cref="DriverShaders3D"/>).</summary>
    public sealed class Optimised
    {
        public required Task Usable { get; init; }
        public required Task<string?> Done { get; init; }
        /// <summary>What keeps one of them from being made on this device, in its compiler's words; known once <see cref="Usable"/> has ended. Only custom surface
        /// shaders are told so: the renderer's own are said when they are made.</summary>
        public string? Problem => Usable is Task<string?> { IsCompletedSuccessfully: true } usable ? usable.Result : null;
        /// <summary>Whether they are there optimised.</summary>
        public bool IsOptimised => Done.IsCompletedSuccessfully && Done.Result is null;
    }

    /// <summary><paramref name="variants"/> being compiled beside the frames, once under <paramref name="key"/> for every
    /// renderer that shares this library.</summary>
    /// <param name="keptWithin">How long is waited for the optimised before they are compiled quickly too; <see cref="KeptWithin"/> where nothing is said.</param>
    public Optimised Optimise(string key, Variant[] variants, TimeSpan? keptWithin = null)
    {
        if (_optimised.TryGetValue(key, out var known)) return known;
        var done = Beside(() => MakeReady(HlslOptimization.Full, variants));
        // What cannot be optimised may still be compiled quickly.
        var usable = device.Backend != Backend.D3D11 ? done : Beside(() =>
            done.Wait(keptWithin ?? KeptWithin) && done.Result is null ? null : MakeReady(HlslOptimization.FastCompile, variants));
        return _optimised[key] = new Optimised { Usable = usable, Done = done };
    }

    /// <summary>The shaders <paramref name="variants"/> compiled by all who compile them before they are drawn with, or what keeps one of them from it.</summary>
    private string? MakeReady(HlslOptimization optimization, Variant[] variants)
    {
        var failed = Prepare(optimization, variants);
        foreach (var variant in variants)
            if (variant.Surfaces is not null && ProblemOf(variant, failed, optimization) is { } problem) return problem;
        GiveDriver(optimization, variants);
        return null;
    }

    /// <summary>What keeps a shader from being made, once it is prepared and <paramref name="failed"/> are the stages in HLSL that did not compile.</summary>
    private string? ProblemOf(in Variant variant, HashSet<string> failed, HlslOptimization optimization)
    {
        try
        {
            var module = Compile(device.Backend, device.ShaderCache, variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly);
            // Without a cache nothing was compiled ahead.
            if (device.Backend != Backend.D3D11 || device.ShaderCache != 0 && !((module[ShaderTarget.Hlsl50].FragmentText ?? module[ShaderTarget.Hlsl50].Text(ShaderStage.Compute)) is { } text && failed.Contains(text))) return null;
            // The compiler's words are a device's to say: another one's, as the game's own draws the frames meanwhile.
            using var other = Device.Open(new DeviceDesc { Backend = device.Backend, ShaderCache = device.ShaderCache });
            other.CreateShader(SourcesOf(module, variant.Name, optimization));
            return null;
        }
        catch (ShaderException problem)
        {
            return problem.Message;
        }
        catch (RhiException problem)
        {
            return ErrorsIn(problem.Diagnostics);
        }
    }

    /// <summary>What an HLSL compiler calls errors, without the warnings beside them and where in a text nobody wrote they are.</summary>
    internal static string ErrorsIn(string diagnostics)
    {
        const string Mark = ": error ";
        var errors = diagnostics.Split('\n').Where(line => line.Contains(Mark, StringComparison.Ordinal)).Select(line => line[(line.IndexOf(Mark, StringComparison.Ordinal) + 2)..].Trim());
        return string.Join("; ", errors) is { Length: > 0 } said ? said : diagnostics.Trim();
    }

    /// <summary>Forgets what was compiled of a shader that is another now, as one that is being written is again and again.</summary>
    public void Forget(string key, in Variant variant)
    {
        _optimised.Remove(key);
        Compiled.TryRemove(KeyOf(device.Backend, variant), out _);
        if (_driver is null) return;
        foreach (var optimization in (ReadOnlySpan<HlslOptimization>)[HlslOptimization.Full, HlslOptimization.FastCompile]) DriverHas.TryRemove(new(_driver.Card, device.Backend, variant, optimization), out _);
    }

    /// <summary><paramref name="work"/> on a thread of its own: the thread pool's are the game's, whose frames would wait for
    /// one while each compiles for a minute.</summary>
    private static Task<string?> Beside(Func<string?> work)
    {
        var done = new Task<string?>(work, TaskCreationOptions.LongRunning);
        ToBegin.Add(done);
        return done;
    }

    /// <summary>What a thread of its own begins. Who begins a thread stands still until it runs, for as long as other programs keep the cores
    /// busy: a frame must not, and the pool's threads are the game's.</summary>
    private static readonly BlockingCollection<Task> ToBegin = BeginAll();

    private static BlockingCollection<Task> BeginAll()
    {
        var waiting = new BlockingCollection<Task>();
        new Thread(() =>
        {
            foreach (var work in waiting.GetConsumingEnumerable()) work.Start(TaskScheduler.Default);
        }) { IsBackground = true, Name = "Begins shaders" }.Start();
        return waiting;
    }

    /// <summary><paramref name="work"/> done for every index up to <paramref name="count"/>, in order, on threads of their own,
    /// a core left out for the game's. They are as important as any other: less so, they would not even begin while other programs keep
    /// the cores busy, and who waits for them would stand still for as long.</summary>
    internal static void OnOwnThreads(int count, Action<int> work)
    {
        var next = -1;
        var threads = new Thread[Math.Min(Math.Max(Environment.ProcessorCount - 1, 1), count)];
        for (var thread = 0; thread < threads.Length; thread++)
        {
            threads[thread] = new Thread(() =>
            {
                for (var index = Interlocked.Increment(ref next); index < count; index = Interlocked.Increment(ref next)) work(index);
            }) { IsBackground = true, Name = "shader compiler" };
            threads[thread].Start();
        }
        // Work that can be held lets the window go on meanwhile.
        WorkInTurns.PauseUntil(() => !Array.Exists(threads, static thread => thread.IsAlive));
        foreach (var thread in threads) thread.Join();
    }

    /// <summary>Told of every shader a library is asked for, with the backend it is for, whether it was compiled
    /// already or not; from any thread. A tool remembers what a run used, to hand it to <see cref="CompileAhead"/> in the
    /// next.</summary>
    public static event Action<Backend, Variant>? Asked;

    /// <summary>The shaders <paramref name="variants"/> compiled ahead, on as many cores, where compiling them is slow:
    /// for Direct3D 12, each with DXC, kept in the process for <see cref="Create"/>; for Direct3D 11, which compiles HLSL
    /// as it makes a shader, every stage at once, its bytecode then waiting in the shader cache. Vulkan's SPIR-V is
    /// written as fast as it is asked for, and there is nothing to do.</summary>
    public void Prepare(params ReadOnlySpan<Variant> variants) => Prepare(HlslOptimization.Full, variants);

    /// <returns>The stages Direct3D 11's compiler did not take.</returns>
    private HashSet<string> Prepare(HlslOptimization optimization, ReadOnlySpan<Variant> variants)
    {
        if (device.Backend is not (Backend.D3D11 or Backend.D3D12)) return [];
        var wanted = new (Backend, Variant)[variants.Length];
        for (var index = 0; index < variants.Length; index++)
        {
            Asked?.Invoke(device.Backend, variants[index]);
            wanted[index] = (device.Backend, variants[index]);
        }
        return CompileAll(wanted, device.ShaderCache, (target, text) => device.PrecompileHlsl(target, text, Allowed(optimization)));
    }

    /// <summary>Compiled, and then compiled by the driver, which would hold up a frame for it; how many the driver took, less
    /// those it has had in this process. Returns once it has them all, whoever asked it for them.</summary>
    internal int PrepareDriver(HlslOptimization optimization, Variant[] variants)
    {
        Prepare(optimization, variants);
        return GiveDriver(optimization, variants);
    }

    private int GiveDriver(HlslOptimization optimization, Variant[] variants)
    {
        if (_driver is null) return 0;
        var wanted = new List<(ShaderSources, ShaderAttribute[])>();
        var mine = new Dictionary<DriverKey, TaskCompletionSource>();
        var others = new List<Task>();
        var made = 0;
        try
        {
            foreach (var variant in variants)
            {
                var key = new DriverKey(_driver.Card, device.Backend, variant, optimization);
                var asking = new TaskCompletionSource();
                var asked = DriverHas.GetOrAdd(key, asking);
                if (asked != asking)
                {
                    if (!mine.ContainsKey(key)) others.Add(asked.Task);
                    continue;
                }
                mine.Add(key, asking);
                try
                {
                    var module = Compile(device.Backend, device.ShaderCache, variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly);
                    // The renderer's own compute shaders are made before the first frame.
                    if (module.Has(ShaderStage.Fragment) || variant.Surfaces is not null) wanted.Add((SourcesOf(module, variant.Name, optimization), module.Attributes));
                }
                catch (ShaderException)
                {
                    // Said when the shader is made.
                }
            }
            if (wanted.Count > 0) made = _driver.Compile(wanted);
        }
        finally
        {
            foreach (var (key, asking) in mine)
            {
                // What the driver did not take may be asked of it again.
                if (made < wanted.Count) DriverHas.TryRemove(key, out _);
                asking.SetResult();
            }
        }
        // Only now, with this one's own done: two that wait for each other's would wait for ever.
        Task.WaitAll(others);
        return made;
    }

    /// <summary>A shader as a card's driver is given it.</summary>
    internal readonly record struct DriverKey(ulong Card, Backend Backend, Variant Variant, HlslOptimization Optimization);

    /// <summary>What each card's driver was given in this process, by any device: done once it has compiled it.</summary>
    internal static readonly ConcurrentDictionary<DriverKey, TaskCompletionSource> DriverHas = new();

    private readonly DriverShaders3D? _driver = DriverShaders3D.For(device);

    /// <summary>The names of the shaders this device may run: every embedded file that no other includes, less those that
    /// read their pictures the way this device does not and, without <paramref name="meshShaders"/>, those of mesh
    /// shaders.</summary>
    public static IEnumerable<string> Whole(bool pictureTable, bool meshShaders)
    {
        var names = typeof(ShaderLibrary3D).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal) && name.EndsWith(FileEnd, StringComparison.Ordinal))
            .Select(name => name[Prefix.Length..^FileEnd.Length]).ToHashSet(StringComparer.Ordinal);
        var included = names.SelectMany(name => Lines(name + FileEnd)).Select(IncludedBy).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return names.Where(name => !included.Contains(name + FileEnd) && !name.EndsWith(ForChecking, StringComparison.Ordinal)
            && (pictureTable ? !name.EndsWith(ReadsArray, StringComparison.Ordinal) : !names.Contains(name + ReadsArray))
            && (meshShaders || !Source(name + FileEnd).Contains(MeshStage, StringComparison.Ordinal)));
    }

    /// <summary>The shaders <paramref name="wanted"/> names compiled before a device asks for them, on every core: for
    /// Direct3D 12, with DXC, kept in the process; for Direct3D 11, every HLSL stage's bytecode in the shader cache
    /// <paramref name="cache"/> (fluxion-rhi's hooks), where the devices opened with it look it up. Vulkan's SPIR-V is
    /// written as fast as it is asked for.</summary>
    public static void CompileAhead(nint cache, IReadOnlyList<(Backend Backend, Variant Variant)> wanted) =>
        CompileAll(wanted, cache, (target, text) => Fluxion.Rhi.Rhi.PrecompileHlsl(cache, target, text, Allowed(HlslOptimization.Full)));

    /// <returns>The stages of Direct3D 11's that did not compile.</returns>
    private static HashSet<string> CompileAll(IReadOnlyList<(Backend Backend, Variant Variant)> wanted, nint cache, Func<string, string, Result> precompileHlsl)
    {
        var modules = new CompiledShader?[wanted.Count];
        // What is kept needs no thread, which might come to its turn only after seconds on a busy computer.
        var missing = new List<int>();
        for (var index = 0; index < modules.Length; index++)
        {
            var (backend, variant) = wanted[index];
            if (backend is Backend.D3D11 or Backend.D3D12 && !Compiled.TryGetValue(KeyOf(backend, variant), out modules[index])) missing.Add(index);
        }
        // What fails here fails again, and is said, when the shader is made.
        OnOwnThreads(missing.Count, next =>
        {
            var index = missing[next];
            var (backend, variant) = wanted[index];
            try
            {
                modules[index] = Compile(backend, cache, variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly);
            }
            catch (ShaderException)
            {
            }
        });
        var stages = new HashSet<(string Target, string Text)>();
        for (var index = 0; index < modules.Length; index++)
        {
            if (wanted[index].Backend != Backend.D3D11 || modules[index]?[ShaderTarget.Hlsl50] is not { } hlsl) continue;
            if (hlsl.VertexText is { } vertex) stages.Add((HlslTarget.Vertex, vertex));
            if (hlsl.FragmentText is { } fragment) stages.Add((HlslTarget.Fragment, fragment));
            if (hlsl.Text(ShaderStage.Compute) is { } compute) stages.Add((HlslTarget.Compute, compute));
        }
        // FXC's time grows faster than a stage's length: the longest first, a core taking one stage at a time, so that no
        // long one is left to the end.
        var longestFirst = stages.OrderByDescending(stage => stage.Text.Length).ToArray();
        var results = new Result[longestFirst.Length];
        OnOwnThreads(longestFirst.Length, index => results[index] = precompileHlsl(longestFirst[index].Target, longestFirst[index].Text));
        return longestFirst.Where((_, index) => results[index] == Result.ShaderFailed).Select(stage => stage.Text).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The shader <paramref name="name"/> (no extension) for this device, with what it binds; a lit pass with
    /// only the material extensions <paramref name="features"/> names compiled in, and the custom surface shaders
    /// <paramref name="surfaces"/> writes (<see cref="Surfaces"/>); one that draws depth alone where
    /// <paramref name="depthOnly"/> says; quickly compiled where <paramref name="optimization"/> does.</summary>
    public (Fluxion.Rhi.Shader Shader, CompiledShader Module) Create(string name, uint features = AllFeatures, string? surfaces = null,
                                                                     bool depthOnly = false, HlslOptimization optimization = HlslOptimization.Full)
    {
        WorkInTurns.MayPause();
        Asked?.Invoke(device.Backend, new Variant(name, features, surfaces, depthOnly));
        var module = Compile(device.Backend, device.ShaderCache, name, features, surfaces, depthOnly);
        return (device.CreateShader(SourcesOf(module, name, optimization)), module);
    }

    /// <summary>For the tests: Direct3D 11's shaders are never optimised, which takes minutes and draws the same.</summary>
    internal static bool NeverOptimised;

    private static HlslOptimization Allowed(HlslOptimization optimization) => NeverOptimised ? HlslOptimization.FastCompile : optimization;

    private static ShaderSources SourcesOf(CompiledShader module, string name, HlslOptimization optimization)
    {
        var (hlsl, dxil, spirv) = (module[ShaderTarget.Hlsl50], module[ShaderTarget.Dxil], module[ShaderTarget.SpirvVulkan]);
        return new ShaderSources
        {
            HlslVertex = hlsl.VertexText, HlslFragment = hlsl.FragmentText, HlslCompute = hlsl.Text(ShaderStage.Compute),
            DxilVertex = dxil.Bytes(ShaderStage.Vertex), DxilFragment = dxil.Bytes(ShaderStage.Fragment), DxilCompute = dxil.Bytes(ShaderStage.Compute),
            DxilTask = dxil.Bytes(ShaderStage.Task), DxilMesh = dxil.Bytes(ShaderStage.Mesh),
            SpirvVertex = spirv.VertexWords, SpirvFragment = spirv.FragmentWords, SpirvCompute = spirv.Words(ShaderStage.Compute),
            SpirvTask = spirv.Words(ShaderStage.Task), SpirvMesh = spirv.Words(ShaderStage.Mesh),
            Label = name, HlslOptimization = Allowed(optimization),
        };
    }

    /// <summary>Compute pipelines that are made on other threads for whoever asks for them, by the name of their shader.</summary>
    private readonly Dictionary<string, (PipelineInMaking Making, Fluxion.Rhi.Shader Shader)> _begun = [];

    /// <summary>Begins with the compute pipelines of <paramref name="variants"/> on several threads, those that draw left out. A renderer asks
    /// <see cref="CreateCompute"/> for a hundred of them one after the other, and finds each there. Where only the device's own thread makes pipelines, each
    /// is made as it is asked for.</summary>
    public void BeginComputes(ReadOnlySpan<Variant> variants)
    {
        if (device.Backend is not (Backend.D3D12 or Backend.Vulkan)) return;
        foreach (var variant in variants)
        {
            if (_begun.ContainsKey(variant.Name)) continue;
            WorkInTurns.MayPause();
            try
            {
                var module = Compile(device.Backend, device.ShaderCache, variant.Name, variant.Features, variant.Surfaces, variant.DepthOnly);
                if (!module.Has(ShaderStage.Compute)) continue;
                var shader = device.CreateShader(SourcesOf(module, variant.Name, HlslOptimization.Full));
                _begun[variant.Name] = (device.BeginComputePipeline(shader, variant.Name, BackgroundWork.Awaited), shader);
            }
            catch (Exception failed) when (failed is ShaderException or RhiException)
            {
                // Said when it is asked for.
            }
        }
    }

    /// <summary>Lets go of the pipelines begun that nobody asked for.</summary>
    /// <returns>Their names.</returns>
    public IReadOnlyList<string> LetGoOfBegun()
    {
        string[] left = [.. _begun.Keys];
        foreach (var name in left)
        {
            try { device.Destroy(TakeBegun(name)); }
            catch (RhiException) { /* The driver made none, and nobody wanted it. */ }
        }
        return left;
    }

    private Pipeline TakeBegun(string name)
    {
        _begun.Remove(name, out var begun);
        try { return begun.Making.Finish(); }
        finally { device.Destroy(begun.Shader); }
    }

    /// <param name="surfaces">The custom surface shader it runs, where it does.</param>
    public Pipeline CreateCompute(string name, string? surfaces = null, HlslOptimization optimization = HlslOptimization.Full)
    {
        if (surfaces is null && optimization == HlslOptimization.Full && _begun.TryGetValue(name, out var begun))
        {
            Asked?.Invoke(device.Backend, new Variant(name));
            WorkInTurns.PauseUntil(() => begun.Making.IsReady);
            return TakeBegun(name);
        }
        var (shader, _) = Create(name, surfaces: surfaces, optimization: optimization);
        try
        {
            return device.CreateComputePipeline(shader, name);
        }
        finally
        {
            device.Destroy(shader);
        }
    }

    /// <summary>The custom surface shaders <paramref name="surfaces"/> as custom-surfaces.fxs says them: each a
    /// function, and which runs for a material's number.</summary>
    public static string Surfaces(IReadOnlyList<SurfaceShader3D> surfaces)
    {
        var only = surfaces.Count == 1 ? surfaces[0] : null;
        var text = new StringBuilder($"const uint custom_shaders = {surfaces.Count}u;\nconst uint custom_number = {only?.Number ?? 0}u;\n");
        foreach (var surface in surfaces) text.Append(surface.SurfacePart());
        text.Append("\nvoid custom_surface(uint number) {\n    ");
        for (var index = 0; index < surfaces.Count; index++)
            text.Append(index == 0 ? "" : " else ").Append($"if (number == {surfaces[index].Number}u) {{\n        {surfaces[index].FunctionName}();\n        {(surfaces[index].SaysShade ? "shade_is_own = 1.0;\n    " : "")}}}");
        return text.Append("\n}\n").ToString();
    }

    private static (Backend, string) KeyOf(Backend backend, in Variant variant) =>
        (backend, (variant.Features == AllFeatures ? variant.Name : $"{variant.Name}/{variant.Features}")
                  + (variant.Surfaces is null ? "" : "/" + variant.Surfaces)
                  + (variant.DepthOnly ? "/depth" : ""));

    private static CompiledShader Compile(Backend backend, nint cache, string name, uint features, string? surfaces, bool depthOnly)
    {
        var key = KeyOf(backend, new(name, features, surfaces, depthOnly));
        if (Compiled.TryGetValue(key, out var kept)) return kept;
        var target = backend switch
        {
            Backend.D3D11 => ShaderTargets.Hlsl50,
            Backend.D3D12 => ShaderTargets.Dxil,
            Backend.Vulkan => ShaderTargets.SpirvVulkan,
            _ => throw new NotSupportedException($"the 3D renderer draws with Direct3D 11, Direct3D 12 or Vulkan, not {backend}"),
        };
        var source = Source(name + FileEnd, features, surfaces);
        var compiled = Fluxion.ShaderCompiler.ShaderCompiler.Compile(source,
                                                                     new ShaderOptions { Targets = target, DepthOnly = depthOnly, DxilCache = cache });
        if (!compiled.Ok) throw new ShaderException(compiled.Status, $"{name}.fxs:\n{compiled.Log}");
        return Compiled[key] = compiled;
    }

    /// <summary>Whether the renderer embeds the shader <paramref name="name"/>.</summary>
    public static bool Embeds(string name) => typeof(ShaderLibrary3D).Assembly.GetManifestResourceInfo(Prefix + name + ".fxs") is not null;

    /// <summary>An embedded shader's text with its includes in place, features.fxs said as <paramref name="features"/>
    /// names.</summary>
    public static string Source(string file, uint features = AllFeatures, string? surfaces = null)
    {
        var text = new StringBuilder();
        var included = new HashSet<string>(StringComparer.Ordinal);
        Append(text, file, included, features, surfaces);
        return text.ToString();
    }

    private static void Append(StringBuilder text, string file, HashSet<string> included, uint features, string? surfaces)
    {
        if (!included.Add(file)) return;
        if (file == FeaturesFile && features != AllFeatures)
        {
            text.Append($"const uint material_features = {features}u;\n");
            return;
        }
        // A pass has the one or the other.
        if (file is SurfacesFile or VertexFile && surfaces is not null)
        {
            text.Append(surfaces);
            return;
        }
        foreach (var line in Lines(file))
        {
            if (IncludedBy(line) is { } other) Append(text, other, included, features, surfaces);
            else text.Append(line).Append('\n');
        }
    }

    private static IEnumerable<string> Lines(string file)
    {
        using var stream = typeof(ShaderLibrary3D).Assembly.GetManifestResourceStream(Prefix + file)
            ?? throw new InvalidOperationException($"the 3D renderer has no shader {file}");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line) yield return line;
    }

    /// <summary>The file a line puts in its place; null for any other line.</summary>
    private static string? IncludedBy(string line) =>
        line.StartsWith(IncludeMark, StringComparison.Ordinal) ? line[IncludeMark.Length..line.LastIndexOf('"')] : null;
}
