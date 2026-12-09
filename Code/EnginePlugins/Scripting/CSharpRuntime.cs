// SPDX-License-Identifier: BSD-3-Clause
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
    }

    /// <summary>The project file, as the module's path.</summary>
    public string Project { get; }

    public ulong Module { get; }

    public Assembly Assembly { get; }

    /// <summary>Where its build wrote the assembly and what it references; null for code handed in built.</summary>
    public string? OutputFolder { get; }

    /// <summary>How many objects of the code before it were made again in it, when it took that code's place.</summary>
    public int Remade { get; internal set; }

    internal ScriptHost Host { get; }

    internal ProjectLoadContext Context { get; }
}

/// <summary>Where a project's code is loaded: collectible, so newer code can take its place. The code of the other
/// projects loaded, the Plugins project's for the Game project, comes from their own contexts; the engine's comes from
/// the default one.</summary>
internal sealed class ProjectLoadContext(string name, IReadOnlyList<ProjectCode> others) : AssemblyLoadContext(name, isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        foreach (var other in others)
            if (string.Equals(other.Assembly.GetName().Name, assemblyName.Name, StringComparison.Ordinal)) return other.Assembly;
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
/// <para>A project whose code another loaded project uses, the Plugins project for the Game project, is loaded once:
/// a change to it is applied by running the game again.</para>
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
    /// there. That load then needs no source: <c>host.Reload(module, [])</c>.</summary>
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
        byte[] image;
        byte[]? symbols = null;
        string? outputFolder = null;
        if (!source.IsEmpty) image = source.ToArray();
        else
        {
            ProjectBuildResult? result;
            lock (_guard) _built.Remove(path, out result);
            result ??= ProjectBuild.Run(path);
            foreach (var said in result.Diagnostics)
                host.Report(module, said.Severity, said.Message, said.File, said.Line, said.Column, said.Code);
            if (result.Image is { } compiled)
            {
                // Compiled in memory, against the references of the project's last MSBuild build.
                image = compiled;
                symbols = result.Symbols;
            }
            else if (result.AssemblyPath is { } assemblyPath)
            {
                image = File.ReadAllBytes(assemblyPath);
                var symbolsPath = Path.ChangeExtension(assemblyPath, ".pdb");
                if (File.Exists(symbolsPath)) symbols = File.ReadAllBytes(symbolsPath);
                outputFolder = Path.GetDirectoryName(assemblyPath);
            }
            else return null;
        }
        if (_live.TryGetValue(path, out var previous) && UserOf(previous) is { } user)
        {
            host.Report(module, Severity.Error, $"{user.Assembly.GetName().Name} uses {previous.Assembly.GetName().Name}, so a change to it is applied by running the game again", path);
            return null;
        }
        if (outputFolder is not null && ChangedUnder(image, outputFolder) is { } changed)
        {
            host.Report(module, Severity.Error, $"{changed} was built again too, and its change is applied by running the game again", path);
            return null;
        }
        var others = _live.Values.Where(code => !string.Equals(code.Project, path, StringComparison.OrdinalIgnoreCase)).ToList();
        var context = new ProjectLoadContext($"{Path.GetFileNameWithoutExtension(path)} {host.Version(module) + 1}", others);
        try
        {
            using var imageStream = new MemoryStream(image, writable: false);
            using var symbolsStream = symbols is null ? null : new MemoryStream(symbols, writable: false);
            var assembly = context.LoadFromStream(imageStream, symbolsStream);
            if (StaleAgainst(assembly) is { } stale)
            {
                context.Unload();
                host.Report(module, Severity.Error, stale, path);
                return null;
            }
            // Hands its scripts, components and systems to the engine's tables before anything of it runs.
            RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
            var code = new ProjectCode(path, module, host, context, assembly, outputFolder ?? previous?.OutputFolder);
            _live[path] = code;
            return code;
        }
        catch (Exception failure) when (failure is BadImageFormatException or FileLoadException or TypeInitializationException or IOException)
        {
            context.Unload();
            host.Report(module, Severity.Error, $"the built code does not load: {failure.InnerException?.Message ?? failure.Message}", path);
            return null;
        }
    }

    /// <summary>Why code built against another scripting API of the engine than the one running is refused, or null.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    private static string? StaleAgainst(Assembly assembly)
    {
        foreach (var against in assembly.GetCustomAttributes<BuiltAgainstAttribute>())
            if (ScriptApiParts.Of(against.Assembly) is { } running && running.Stamp != against.Stamp)
                return $"it was built against another {against.Assembly} than the one running, whose scripting API differs: build it again";
        return null;
    }

    /// <summary>Another loaded project whose code uses <paramref name="code"/>'s, or null.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = LoadsAtRunTime)]
    private ProjectCode? UserOf(ProjectCode code)
    {
        var name = code.Assembly.GetName().Name;
        foreach (var other in _live.Values)
            if (other != code && other.Assembly.GetReferencedAssemblies().Any(used => used.Name == name)) return other;
        return null;
    }

    /// <summary>The name of a loaded project's assembly that this build references and wrote anew beside it, or
    /// null.</summary>
    private string? ChangedUnder(byte[] image, string outputFolder)
    {
        using var reader = new PEReader(new MemoryStream(image, writable: false));
        var metadata = reader.GetMetadataReader();
        foreach (var handle in metadata.AssemblyReferences)
        {
            var name = metadata.GetString(metadata.GetAssemblyReference(handle).Name);
            var loaded = _live.Values.FirstOrDefault(code => code.Assembly.GetName().Name == name);
            var built = Path.Combine(outputFolder, name + ".dll");
            if (loaded is null || !File.Exists(built)) continue;
            if (VersionIdOf(built) != loaded.Assembly.ManifestModule.ModuleVersionId) return name;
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
        var reload = new CodeReload([older.Assembly], [newer.Assembly]);
        foreach (var application in _applications) reload.Apply(application);
        foreach (var world in _worlds) reload.Apply(world);
        newer.Remade = reload.Remade;
        foreach (var lost in reload.Lost) newer.Host.Report(newer.Module, Severity.Warning, lost, newer.Project);
    }

    void IScriptRuntime.Unload(object unit)
    {
        var code = (ProjectCode)unit;
        if (_live.TryGetValue(code.Project, out var current) && current == code) _live.Remove(code.Project);
        code.Context.Unload();
    }
}
