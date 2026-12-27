// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Application;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>A C# project's code, loaded: a module's unit in the C# runtime.</summary>
public sealed class ProjectCode
{
    internal ProjectCode(string project, ulong module, ScriptHost host, ProjectLoadContext context, Assembly assembly, string? outputFolder)
    {
        Project = project;
        Module = module;
        Host = host;
        Context = context;
        Assembly = assembly;
        OutputFolder = outputFolder;
        Api = ScriptApiParts.Of(assembly.GetName().Name!);
    }

    /// <summary>The project file, as the module's path.</summary>
    public string Project { get; }

    public ulong Module { get; }

    /// <summary>Its code now: a project reloaded together with another one that it uses, or that uses it, takes its
    /// newer code in place.</summary>
    public Assembly Assembly { get; private set; }

    /// <summary>Where its build wrote the assembly and what it references; null for code handed in built.</summary>
    public string? OutputFolder { get; private set; }

    /// <summary>How many objects of the code before it were made again in it, when it took that code's place.</summary>
    public int Remade { get; internal set; }

    /// <summary>How many components of entities were made again with it, as their fields changed.</summary>
    public int RemadeComponents { get; internal set; }

    internal ScriptHost Host { get; }

    internal ProjectLoadContext Context { get; private set; }

    /// <summary>What it gave the scripting API as it loaded, taken back as it goes.</summary>
    internal ScriptApiPart? Api { get; private set; }

    /// <summary>The other projects' newer code loaded with this one, which takes their older code's place in the same
    /// reload.</summary>
    internal List<Companion> Companions { get; } = [];

    /// <summary>The contexts of the other projects' older code, unloaded with this one's.</summary>
    internal List<ProjectLoadContext> Retired { get; } = [];

    /// <summary>Takes newer code in place: the context of the older, to be unloaded.</summary>
    internal ProjectLoadContext Swap(Companion newer)
    {
        var older = Context;
        (Context, Assembly, OutputFolder) = (newer.Context, newer.Assembly, newer.OutputFolder ?? OutputFolder);
        Api = ScriptApiParts.Of(newer.Assembly.GetName().Name!);
        return older;
    }
}

/// <summary>Another project's newer code, loaded in a reload of the one it uses or that uses it.</summary>
internal sealed record Companion(ProjectCode Code, ProjectLoadContext Context, Assembly Assembly, string? OutputFolder);

/// <summary>Where a project's code is loaded: collectible, so newer code can take its place. The code of the other
/// projects loaded, the Plugins project's for the Game project, comes from the assemblies given; the engine's comes
/// from the default one.</summary>
internal sealed class ProjectLoadContext(string name, IReadOnlyList<Assembly> others) : AssemblyLoadContext(name, isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        foreach (var other in others)
            if (string.Equals(other.GetName().Name, assemblyName.Name, StringComparison.Ordinal)) return other;
        return null;
    }
}

/// <summary>
/// The C# runtime of the scripting core's host. Each of its modules is a C# project, a <c>.csproj</c>, built with
/// MSBuild and loaded with its symbols in a collectible context of its own.
/// <para>A reload builds the project again and loads the newer code beside the older. The objects of the older code
/// in every application and world attached here are then made again in the newer code with their fields kept (see
/// <see cref="CodeReload"/>), and the older code is unloaded. A build that fails leaves the older code running, and
/// its errors become the module's diagnostics with file, line and column.</para>
/// <para>A project whose code another loaded project uses, the Plugins project for the Game project, is reloaded
/// together with it, as one reload: the Game project is built again against the newer Plugins code (a development run
/// builds it ahead, otherwise MSBuild does), and both are loaded and swapped. Likewise when a Game build wrote the
/// Plugins assembly anew beside it.</para>
/// <para>The scripts' hooks are run by each world's <see cref="Scripts"/>, so the host finds no entry in a C# module.
/// Code is loaded at run time only by a build run by the JIT; a NativeAOT build has its code built in.</para>
/// </summary>
public sealed class CSharpRuntime : IScriptRuntime
{
    private const string LoadsAtRunTime = "The C# runtime loads code only where the JIT runs: a NativeAOT build says so and loads nothing.";
    private readonly Lock _guard = new();
    private readonly Dictionary<string, ProjectBuildResult> _built = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ProjectCode> _live = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GameApplication> _applications = [];
    private readonly List<GameWorld> _worlds = [];

    /// <summary>A project's code to load: its assembly and symbols, and the folder its build wrote them to, null for
    /// code compiled in memory or handed in.</summary>
    private sealed record BuiltCode(string Project, byte[] Image, byte[]? Symbols, string? OutputFolder);

    public string Name => "C#";

    public string[] Extensions => [".csproj"];

    /// <summary>The code each project has loaded now.</summary>
    public IReadOnlyCollection<ProjectCode> Loaded => _live.Values;

    /// <summary>The code a module has loaded now, or null.</summary>
    public ProjectCode? CodeOf(ulong module) => _live.Values.FirstOrDefault(code => code.Module == module);

    /// <summary>An application whose game state and world take each project's newer code as it is reloaded.</summary>
    public void Attach(GameApplication application) => _applications.Add(application);

    /// <summary>A world of its own, with no application, that takes each project's newer code as it is reloaded.</summary>
    public void Attach(GameWorld world) => _worlds.Add(world);

    public void Detach(GameApplication application) => _applications.Remove(application);

    public void Detach(GameWorld world) => _worlds.Remove(world);

    /// <summary>A build made ahead, on another thread, for the project's next load or reload to take instead of building
    /// there. That load then needs no source: <c>host.Reload(module, [])</c>. A build of the project that uses the
    /// one reloaded is taken by that reload.</summary>
    public void Built(ProjectBuildResult result)
    {
        lock (_guard) _built[result.Project] = result;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = LoadsAtRunTime)]
    object? IScriptRuntime.Load(ScriptHost host, ulong module, string path, ReadOnlySpan<byte> source)
    {
        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            host.Report(module, Severity.Error, "C# code is loaded at run time only by a build run by the JIT: a NativeAOT build has it built in", path);
            return null;
        }
        path = Path.GetFullPath(path);
        var built = source.IsEmpty ? BuildOf(host, module, path, buildNow: true) : new BuiltCode(path, source.ToArray(), null, null);
        if (built is null) return null;
        _live.TryGetValue(path, out var previous);
        // What is reloaded with it as one: the project that uses it, built again against it, or the project it uses
        // when its build wrote that one anew beside it. Each is loaded before what uses it.
        var batch = new List<(BuiltCode Code, ProjectCode? Replaces)> { (built, previous) };
        if (previous is not null && UserOf(previous) is { } user)
        {
            if (BuildOf(host, user.Module, user.Project, buildNow: source.IsEmpty) is not { } userBuilt)
            {
                host.Report(module, Severity.Error, $"{NameOf(user)} uses {NameOf(previous)} and did not build against its newer code, so the code before runs on", path);
                return null;
            }
            batch.Add((userBuilt, user));
        }
        else if (built.OutputFolder is { } folder && ChangedUnder(built.Image, folder) is { } used)
        {
            if (previous is null)
            {
                host.Report(module, Severity.Error, $"{NameOf(used)} was built again too, and its change is applied by running the game again", path);
                return null;
            }
            batch.Insert(0, (FromFile(used.Project, Path.Combine(folder, NameOf(used) + ".dll")), used));
        }
        var projects = batch.Select(entry => entry.Code.Project).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = _live.Values.Where(code => !projects.Contains(code.Project)).Select(code => code.Assembly).ToList();
        var loaded = new List<(ProjectLoadContext Context, Assembly Assembly)>(batch.Count);
        object? Fail(string message)
        {
            foreach (var (context, _) in loaded) context.Unload();
            host.Report(module, Severity.Error, message, path);
            return null;
        }
        try
        {
            foreach (var (code, replaces) in batch)
            {
                var context = new ProjectLoadContext($"{Path.GetFileNameWithoutExtension(code.Project)} {host.Version(replaces?.Module ?? module) + 1}", [.. others]);
                using var imageStream = new MemoryStream(code.Image, writable: false);
                using var symbolsStream = code.Symbols is null ? null : new MemoryStream(code.Symbols, writable: false);
                var assembly = context.LoadFromStream(imageStream, symbolsStream);
                loaded.Add((context, assembly));
                others.Add(assembly);
                if (StaleAgainst(assembly, context) is { } stale) return Fail(stale);
            }
            // Hands their scripts, components and systems to the engine's tables before anything of them runs.
            foreach (var (_, assembly) in loaded) RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
        }
        catch (Exception failure) when (failure is BadImageFormatException or FileLoadException or TypeInitializationException or IOException)
        {
            return Fail($"the built code does not load: {failure.InnerException?.Message ?? failure.Message}");
        }
        ProjectCode? made = null;
        var companions = new List<Companion>();
        for (var index = 0; index < batch.Count; index++)
        {
            var ((project, _, _, outputFolder), replaces) = batch[index];
            var (context, assembly) = loaded[index];
            if (replaces is not null && replaces != previous) companions.Add(new Companion(replaces, context, assembly, outputFolder));
            else made = new ProjectCode(path, module, host, context, assembly, outputFolder ?? previous?.OutputFolder);
        }
        made!.Companions.AddRange(companions);
        _live[path] = made;
        return made;
    }

    /// <summary>A project's newer code from the build made ahead for it, or from building it now when
    /// <paramref name="buildNow"/>; null when it did not build. What the build said becomes the module's
    /// diagnostics.</summary>
    private BuiltCode? BuildOf(ScriptHost host, ulong module, string project, bool buildNow)
    {
        ProjectBuildResult? result;
        lock (_guard) _built.Remove(project, out result);
        if (result is null && !buildNow) return null;
        result ??= ProjectBuild.Run(project);
        foreach (var said in result.Diagnostics)
            host.Report(module, said.Severity, said.Message, said.File, said.Line, said.Column, said.Code);
        // Compiled in memory, against the references of the project's last MSBuild build, or written by MSBuild.
        if (result.Image is { } image) return new BuiltCode(project, image, result.Symbols, null);
        return result.AssemblyPath is { } assemblyPath ? FromFile(project, assemblyPath) : null;
    }

    private static BuiltCode FromFile(string project, string assemblyPath)
    {
        var symbolsPath = Path.ChangeExtension(assemblyPath, ".pdb");
        return new BuiltCode(project, File.ReadAllBytes(assemblyPath), File.Exists(symbolsPath) ? File.ReadAllBytes(symbolsPath) : null,
                         Path.GetDirectoryName(assemblyPath));
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    private static string NameOf(ProjectCode code) => code.Assembly.GetName().Name!;

    /// <summary>Why code built against another scripting API than the one it would run with is refused, or null. Each
    /// assembly it was built against is the one its context gives for that name: another project's newer code loaded
    /// with it, or the engine's, compared by the stamp it carries, whether or not its own code has run yet.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    private static string? StaleAgainst(Assembly assembly, ProjectLoadContext context)
    {
        foreach (var against in assembly.GetCustomAttributes<BuiltAgainstAttribute>())
        {
            Assembly running;
            try
            {
                running = context.LoadFromAssemblyName(new AssemblyName(against.Assembly));
            }
            catch (Exception missing) when (missing is FileNotFoundException or FileLoadException)
            {
                return $"it was built against {against.Assembly}, which is not here";
            }
            if (running.GetCustomAttribute<ScriptApiStampAttribute>() is { } stamp && stamp.Stamp != against.Stamp)
                return $"it was built against another {against.Assembly} than the one running, whose scripting API differs: build it again";
        }
        return null;
    }

    /// <summary>Another loaded project whose code uses <paramref name="code"/>'s, or null: the one a reload of it
    /// takes a newer build of, built against it.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    public ProjectCode? UserOf(ProjectCode code)
    {
        var name = code.Assembly.GetName().Name;
        foreach (var other in _live.Values)
            if (other != code && other.Assembly.GetReferencedAssemblies().Any(used => used.Name == name)) return other;
        return null;
    }

    /// <summary>The loaded project whose assembly this build references and wrote anew beside it, or null.</summary>
    private ProjectCode? ChangedUnder(byte[] image, string outputFolder)
    {
        using var reader = new PEReader(new MemoryStream(image, writable: false));
        var metadata = reader.GetMetadataReader();
        foreach (var handle in metadata.AssemblyReferences)
        {
            var name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
            var loaded = _live.Values.FirstOrDefault(code => code.Assembly.GetName().Name == name);
            var built = Path.Combine(outputFolder, name + ".dll");
            if (loaded is null || !File.Exists(built)) continue;
            if (VersionIdOf(built) != loaded.Assembly.ManifestModule.ModuleVersionId) return loaded;
        }
        return null;
    }

    private static Guid VersionIdOf(string assemblyPath)
    {
        using var reader = new PEReader(File.OpenRead(assemblyPath));
        var metadata = reader.GetMetadataReader();
        return metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
    }

    bool IScriptRuntime.Find(object unit, string name, ReflectType hookType, out ScriptEntry entry)
    {
        entry = default;
        return false;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = LoadsAtRunTime)]
    void IScriptRuntime.Migrate(object oldUnit, object newUnit)
    {
        var (older, newer) = ((ProjectCode)oldUnit, (ProjectCode)newUnit);
        var reload = new CodeReload([older.Assembly, .. newer.Companions.Select(companion => companion.Code.Assembly)],
                                    [newer.Assembly, .. newer.Companions.Select(companion => companion.Assembly)]);
        foreach (var application in _applications) reload.Apply(application);
        foreach (var world in _worlds) reload.Apply(world);
        foreach (var companion in newer.Companions) older.Retired.Add(companion.Code.Swap(companion));
        newer.Companions.Clear();
        reload.Finish();
        (newer.Remade, newer.RemadeComponents) = (reload.Remade, reload.RemadeComponents);
        foreach (var lost in reload.Lost) newer.Host.Report(newer.Module, Severity.Warning, lost, newer.Project);
    }

    void IScriptRuntime.Unload(object unit)
    {
        var code = (ProjectCode)unit;
        if (_live.TryGetValue(code.Project, out var current) && current == code) _live.Remove(code.Project);
        if (code.Api is { } api) ScriptApiParts.Remove(api);
        code.Context.Unload();
        foreach (var retired in code.Retired) retired.Unload();
        code.Retired.Clear();
    }
}
