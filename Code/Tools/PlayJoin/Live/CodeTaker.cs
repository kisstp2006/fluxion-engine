// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>Has the game go on in newer code of its own projects, which the editor compiled as it was saved. It is read and loaded beside the game;
/// between two frames all that lives is made again in it.</summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = TakenByJit)]
[UnconditionalSuppressMessage("AOT", "IL3050", Justification = TakenByJit)]
internal sealed class CodeTaker(LiveTalk talk, GameApplication application)
{
    private const string TakenByJit = "Only a build run by the JIT says that it can take code.";
    /// <summary>After so many times it is looked whether the older code went from memory.</summary>
    private const int LooksAfter = 25;

    public static bool CanTake => RuntimeFeature.IsDynamicCodeSupported;

    /// <summary>What runs of each project now, by its assembly's name.</summary>
    private readonly Dictionary<string, Assembly> _running = new(StringComparer.Ordinal);
    private readonly List<WeakReference> _older = [];
    private int _times;
    private volatile Loaded? _ready;

    /// <summary>Newer code that waits for the frame to end, or why there is none.</summary>
    private sealed record Loaded(int Number, long Began, NewerCode? Code = null, IReadOnlyList<Assembly>? Older = null, string? Wrong = null);

    /// <summary>Begins to load the assemblies named by a message; the editor asks for the next only once this was answered.</summary>
    public void Take(JsonElement message)
    {
        var (number, began) = (message.WholeOf("n"), Stopwatch.GetTimestamp());
        string[] files = [.. message.ListOf("files").Where(file => file.ValueKind == JsonValueKind.String).Select(file => file.GetString()!)];
        _ = Task.Run(() =>
        {
            try { _ready = Load(number, began, files); }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or BadImageFormatException or CodeRefusedException) { _ready = new(number, began, Wrong: failure.Message); }
            catch (Exception fault) { _ready = new(number, began, Wrong: fault.ToString()); }
            application.Wake();
        });
    }

    /// <summary>Only what is other than what runs is loaded, and what uses that, as its types would be the older ones.</summary>
    private Loaded Load(int number, long began, IReadOnlyList<string> files)
    {
        var (images, older, others, newer) = (new List<CodeImage>(), new List<Assembly>(), new List<Assembly>(), new HashSet<string>(StringComparer.Ordinal));
        foreach (var file in files)
        {
            var (name, image) = (Path.GetFileNameWithoutExtension(file), File.ReadAllBytes(file));
            var running = Running(name);
            using var reader = new PEReader(new MemoryStream(image, writable: false));
            var metadata = reader.GetMetadataReader();
            string[] uses = [.. metadata.AssemblyReferences.Select(used => metadata.GetString(metadata.GetAssemblyReference(used).Name))];
            if (running is not null && running.ManifestModule.ModuleVersionId == metadata.GetGuid(metadata.GetModuleDefinition().Mvid) && !uses.Any(newer.Contains))
            {
                others.Add(running);
                continue;
            }
            if (uses.FirstOrDefault(used => !newer.Contains(used) && Running(used) is null && !IsThere(metadata, used)) is { } missing)
                throw new CodeRefusedException($"{name} uses {missing}, which this game was not started with");
            newer.Add(name);
            if (running is not null) older.Add(running);
            var symbols = Path.ChangeExtension(file, ".pdb");
            images.Add(new($"{name} {_times + 1}", image, File.Exists(symbols) ? File.ReadAllBytes(symbols) : null));
        }
        return images.Count == 0 ? new(number, began) : new(number, began, NewerCode.Load(images, others), older);
    }

    /// <summary>What runs of an assembly: the newest taken in, else what the program was started with.</summary>
    private Assembly? Running(string name)
    {
        if (_running.TryGetValue(name, out var taken)) return taken;
        return AssemblyLoadContext.Default.Assemblies.FirstOrDefault(assembly => assembly.GetName().Name == name);
    }

    private static bool IsThere(MetadataReader metadata, string name)
    {
        var used = metadata.AssemblyReferences.Select(metadata.GetAssemblyReference).First(reference => metadata.GetString(reference.Name) == name);
        try
        {
            AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name) { Version = used.Version });
            return true;
        }
        catch (Exception missing) when (missing is FileNotFoundException or FileLoadException) { return false; }
    }

    // ---- Between two frames

    /// <summary>Puts newer code that is ready in the place of the older. Whether it did: then what was known of components and scripts holds no longer.</summary>
    public bool Swap()
    {
        if (_ready is not { } ready) return false;
        _ready = null;
        if (ready.Code is not { } code)
        {
            Tell(ready, null, ready.Wrong);
            return false;
        }
        CodeReload? reload = null;
        string? wrong = null;
        try
        {
            code.Begin();
            reload = new CodeReload(ready.Older!, code.Assemblies);
            reload.Apply(application);
            reload.Finish();
        }
        catch (CodeRefusedException refused)
        {
            Tell(ready, null, refused.Message);
            return false;
        }
        catch (Exception fault)
        {
            // Some of it is in the newer code by now, and there is no way back.
            wrong = fault.Message;
            Log.Error($"The new code was only partly loaded: {fault}");
        }
        foreach (var assembly in code.Assemblies) _running[assembly.GetName().Name!] = assembly;
        foreach (var assembly in ready.Older!)
        {
            if (assembly.IsCollectible) _older.Add(new(assembly));
            LoadedCode.LetGo(assembly);
        }
        Tell(ready, reload, wrong);
        if (++_times % LooksAfter == 0) LookForOlder();
        return true;
    }

    /// <summary>Older code that something holds stays in memory for as long as the game runs.</summary>
    private void LookForOlder()
    {
        GC.Collect();
        _older.RemoveAll(older => !older.IsAlive);
        if (_older.Count >= LooksAfter) Log.Warning($"{_older.Count} older versions of the game's code are still in memory because the game holds references to them, such as a running thread or an event handler registered with .NET.");
    }

    private void Tell(Loaded taken, CodeReload? reload, string? wrong) => talk.Send(LiveWire.Took, json =>
    {
        json.WriteNumber("n", taken.Number);
        json.WriteNumber("seconds", Math.Round(Stopwatch.GetElapsedTime(taken.Began).TotalSeconds, 3));
        json.WriteBoolean("newer", reload is not null);
        json.WriteNumber("objects", reload?.Remade ?? 0);
        json.WriteNumber("components", reload?.RemadeComponents ?? 0);
        json.WriteStartArray("lost");
        foreach (var lost in reload?.Lost ?? []) json.WriteStringValue(lost);
        json.WriteEndArray();
        if (wrong is not null) json.WriteString("wrong", wrong);
    });
}
