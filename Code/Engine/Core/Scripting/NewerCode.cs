// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Fluxion.Core.Scripting;

/// <summary>An assembly as it was compiled, to be loaded while the program runs.</summary>
/// <param name="Title">What its context is called in a debugger.</param>
/// <param name="Symbols">Without them a debugger and an exception know no lines.</param>
public readonly record struct CodeImage(string Title, byte[] Image, byte[]? Symbols);

/// <summary>Why newer code cannot run in this program.</summary>
public sealed class CodeRefusedException(string why, Exception? inner = null) : Exception(why, inner);

/// <summary>
/// Compiled code loaded beside the code that runs, for a <see cref="CodeReload"/> to put it in the place of the older. Each assembly has a
/// context of its own, so that it can be let go of when newer code comes. The engine's assemblies are the program's.
/// <code>
/// var newer = NewerCode.Load([plugins, game], others: []);
/// newer.Begin();
/// var reload = new CodeReload(older, newer.Assemblies);
/// reload.Apply(application);
/// reload.Finish();
/// foreach (var assembly in older) LoadedCode.LetGo(assembly);
/// </code></summary>
public sealed class NewerCode
{
    private NewerCode(IReadOnlyList<Assembly> assemblies) => Assemblies = assemblies;

    /// <summary>In the order their images were given.</summary>
    public IReadOnlyList<Assembly> Assemblies { get; }

    /// <summary>Loads assemblies, on any thread: nothing of theirs runs yet.</summary>
    /// <param name="images">Each before those that use it.</param>
    /// <param name="others">What runs of the game's other projects, for the code that uses it.</param>
    /// <exception cref="CodeRefusedException">One of them does not load, or was built against another engine than the one that runs. None is
    /// loaded then.</exception>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    public static NewerCode Load(IEnumerable<CodeImage> images, IEnumerable<Assembly> others)
    {
        var known = others.ToList();
        var loaded = new List<Assembly>();
        try
        {
            foreach (var (title, image, symbols) in images)
            {
                var context = new Context(title, [.. known]);
                using var imageStream = new MemoryStream(image, writable: false);
                using var symbolsStream = symbols is null ? null : new MemoryStream(symbols, writable: false);
                Assembly assembly;
                try { assembly = context.LoadFromStream(imageStream, symbolsStream); }
                catch
                {
                    context.Unload();
                    throw;
                }
                LoadedCode.Hold(context);
                loaded.Add(assembly);
                known.Add(assembly);
                if (StaleAgainst(assembly, context) is { } stale) throw new CodeRefusedException(stale);
            }
            return new(loaded);
        }
        catch (Exception failure) when (failure is BadImageFormatException or FileLoadException or IOException or CodeRefusedException)
        {
            Unload(loaded);
            throw failure as CodeRefusedException ?? DoesNotLoad(failure);
        }
    }

    /// <summary>Runs their module initializers, which hand their scripts, components and systems to the engine's tables. On the game's
    /// thread, before anything else of them runs.</summary>
    /// <exception cref="CodeRefusedException">One of them threw. They are let go of.</exception>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    public void Begin()
    {
        try
        {
            foreach (var assembly in Assemblies)
            {
                var name = assembly.GetName().Name!;
                var before = ScriptApiParts.Of(name);
                RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);
                // The newer code has nothing for other languages' scripts any more.
                if (before is not null && ScriptApiParts.Of(name) == before) ScriptApiParts.Remove(before);
            }
        }
        catch (Exception failure) when (failure is TypeInitializationException or BadImageFormatException or FileLoadException or IOException)
        {
            Unload(Assemblies);
            throw DoesNotLoad(failure);
        }
    }

    private static CodeRefusedException DoesNotLoad(Exception failure) => new($"the built code does not load: {failure.InnerException?.Message ?? failure.Message}", failure);

    private static void Unload(IEnumerable<Assembly> assemblies)
    {
        foreach (var assembly in assemblies) LoadedCode.LetGo(assembly);
    }

    /// <summary>Why code built against another scripting API than the one it would run with is refused, or null. Each
    /// assembly it was built against is the one its context gives for that name: another project's newer code loaded
    /// with it, or the engine's, compared by the stamp it carries, whether or not its own code has run yet.</summary>
    [RequiresUnreferencedCode(CodeReload.Why)]
    private static string? StaleAgainst(Assembly assembly, AssemblyLoadContext context)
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

    /// <summary>Where one of them is loaded. The code of the other projects comes from the assemblies given; the engine's from the default
    /// context.</summary>
    private sealed class Context(string name, IReadOnlyList<Assembly> others) : AssemblyLoadContext(name, isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            foreach (var other in others)
                if (string.Equals(other.GetName().Name, assemblyName.Name, StringComparison.Ordinal)) return other;
            return null;
        }
    }
}
