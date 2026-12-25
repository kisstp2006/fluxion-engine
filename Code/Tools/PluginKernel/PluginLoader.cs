// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Runtime.Loader;

namespace Fluxion.Plugins.Kernel;

/// <summary>A plugin's code in memory, loaded when it is first asked for. Each plugin has a context of its own, so that two
/// may bring different versions of one package.</summary>
/// <param name="reloadable">Newer code may take its place. Code compiled ahead of time is not used then, so installed
/// plugins stay until the program ends.</param>
internal sealed class PluginCode(PluginCard card, bool reloadable) : AssemblyLoadContext(card.Id, reloadable)
{
    private static string[] ProgramFiles => ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>What the program brings: never loaded again from a plugin's folder, or its classes would be there twice.</summary>
    private static readonly HashSet<string> OfProgram = [.. ProgramFiles.Select(Path.GetFileNameWithoutExtension).OfType<string>()];

    private readonly Lock _loading = new();
    private readonly bool _fromMemory = card.Place is { FromSource: true };
    private Assembly? _assembly;
    private AssemblyDependencyResolver? _beside;
    private IReadOnlyList<PluginCode> _builtOn = [];

    /// <summary>Who runs the plugin, and is told of what its code throws.</summary>
    public PluginHost? Host { get; init; }

    /// <summary>Why its DLL could not be loaded. A plugin built on it meets that first, and is not to blame.</summary>
    public Exception? LoadFault { get; private set; }

    /// <summary>Names the code of the plugins this one is built on, whose classes it uses, as it is started.</summary>
    public void BuildOn(IReadOnlyList<PluginCode> others) => (_builtOn, LoadFault) = (others, null);

    /// <summary>The DLLs that lie in the program's own folder, without those of .NET.</summary>
    public static IEnumerable<string> FilesOfProgram => ProgramFiles.Where(file => file.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));

    /// <summary>A class of the plugin by its full name, or null.</summary>
    public Type? Find(string name) => Assembly.GetType(name);

    /// <summary>Loads the DLL and those it uses, on any thread: whoever asks for the plugin meanwhile waits for no more than what is left of it.</summary>
    public void LoadAhead()
    {
        try
        {
            foreach (var used in Assembly.GetReferencedAssemblies()) LoadFromAssemblyName(used);
        }
        // Who needs it meets the same fault, and it is told of then.
        catch (Exception fault) when (fault is IOException or BadImageFormatException) { }
    }

    /// <summary>Has the code go from memory once nothing holds it. .NET holds this object until then, so it may hold none of
    /// the code itself.</summary>
    public void LetGo()
    {
        (_assembly, LoadFault, _builtOn) = (null, null, []);
        Unload();
    }

    public string Dll => Path.Combine(card.Folder, card.Dll!);

    private Assembly Assembly
    {
        get
        {
            lock (_loading)
            {
                if (_assembly is not null) return _assembly;
                try
                {
                    LoadFault = null;
                    return _assembly = LoadFile(Dll);
                }
                catch (Exception fault)
                {
                    LoadFault = fault;
                    throw;
                }
            }
        }
    }

    /// <summary>.NET asks here for each DLL the plugin's code uses. Null leaves it to the program's own.</summary>
    protected override Assembly? Load(AssemblyName name)
    {
        if (name.Name is not { } wanted || OfProgram.Contains(wanted)) return null;
        if (Gives(wanted) is { } plugin) return plugin.Assembly;
        if (Beside?.ResolveAssemblyToPath(name) is { } file) return LoadFile(file);
        // A DLL that another plugin brings for those built on it, as one with its interfaces.
        return _builtOn.Select(other => other.Holder(name)).FirstOrDefault(holder => holder is not null)?.LoadFromAssemblyName(name);
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) =>
        Beside?.ResolveUnmanagedDllToPath(unmanagedDllName) is { } file ? LoadUnmanagedDllFromPath(file) : IntPtr.Zero;

    /// <summary>Finds the packages beside the DLL. Null while a build has that away.</summary>
    private AssemblyDependencyResolver? Beside => _beside ??= File.Exists(Dll) ? new(Dll) : null;

    /// <summary>Of the plugins this one is built on, and those they are built on, the one whose DLL is called so.</summary>
    private PluginCode? Gives(string dll) =>
        _builtOn.FirstOrDefault(other => other.IsCalled(dll)) ?? _builtOn.Select(other => other.Gives(dll)).FirstOrDefault(found => found is not null);

    /// <summary>The plugin beside which that DLL lies: this one, or one it is built on.</summary>
    private PluginCode? Holder(AssemblyName dll) =>
        Beside?.ResolveAssemblyToPath(dll) is not null ? this : _builtOn.Select(other => other.Holder(dll)).FirstOrDefault(holder => holder is not null);

    private bool IsCalled(string dll) => string.Equals(Path.GetFileNameWithoutExtension(card.Dll), dll, StringComparison.OrdinalIgnoreCase);

    private Assembly LoadFile(string file)
    {
        if (!_fromMemory) return LoadFromAssemblyPath(file);
        var symbols = Path.ChangeExtension(file, ".pdb");
        using var image = new MemoryStream(File.ReadAllBytes(file));
        // With them a fault names its file and line.
        using var lines = File.Exists(symbols) ? new MemoryStream(File.ReadAllBytes(symbols)) : null;
        return LoadFromStream(image, lines);
    }
}
