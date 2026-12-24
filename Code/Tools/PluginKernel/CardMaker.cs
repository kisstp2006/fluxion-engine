// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Reflection.Metadata;

namespace Fluxion.Plugins.Kernel;

/// <summary>Makes a plugin's card from what its DLL says of itself. Nothing of the DLL is loaded or run, so that a build
/// may do it, and a program for code it does not trust.</summary>
public static class CardMaker
{
    private const string WordsFolder = "words";

    /// <summary>The card of a plugin's DLL.</summary>
    /// <param name="references">The DLLs it was compiled against, for the kinds of rows they define. Where none are
    /// given, those beside it and beside the running program are looked at.</param>
    public static PluginCard Make(string dll, IEnumerable<string>? references = null)
    {
        dll = Path.GetFullPath(dll);
        using var descriptions = new DllDescriptions(references ?? [.. DllsBeside(dll), .. DllsBeside(typeof(CardMaker).Assembly.Location)]);
        var plugin = descriptions.Open(dll);
        var folder = Path.GetDirectoryName(dll)!;

        CodeClass? marked = null;
        var rows = new List<(CodeClass Class, string? Method, CodeAttribute Mark, CodeAttribute[] All)>();
        foreach (var type in plugin.Classes)
        {
            CodeAttribute[] all = [.. plugin.Attributes(type.Definition.GetCustomAttributes())];
            if (all.Any(attribute => attribute.Is<EditorPluginAttribute>()))
                marked = marked is null ? type : throw new PluginCardException(dll, $"two classes are marked [EditorPlugin]: {marked.Name} and {type.Name}");
            rows.AddRange(all.Where(attribute => attribute.IsA<RowAttribute>()).Select(mark => (type, (string?)null, mark, all)));
            foreach (var handle in type.Definition.GetMethods())
            {
                var method = plugin.Reader.GetMethodDefinition(handle);
                CodeAttribute[] ofMethod = [.. plugin.Attributes(method.GetCustomAttributes())];
                if (ofMethod.Any(attribute => attribute.Is<WrapsAttribute>()) && (method.Attributes.HasFlag(MethodAttributes.Static) || all.Any(attribute => attribute.Is<ServiceAttribute>())))
                    throw new PluginCardException(dll, $"{type.Name}.{plugin.Reader.GetString(method.Name)} wraps a row, and is to be a method of an object in a class that is no service: its constructor is handed what is wrapped");
                rows.AddRange(ofMethod.Where(attribute => attribute.IsA<RowAttribute>()).Select(mark => (type, (string?)plugin.Reader.GetString(method.Name), mark, ofMethod)));
            }
        }
        if (marked is null) throw new PluginCardException(dll, "no class is marked [EditorPlugin]");
        if (!marked.IsA<EditorPlugin>()) throw new PluginCardException(dll, $"{marked.Name} is marked [EditorPlugin] and is to derive from {nameof(EditorPlugin)}");

        CodeAttribute[] said = [.. plugin.Attributes(marked.Definition.GetCustomAttributes())];
        var about = said.First(attribute => attribute.Is<EditorPluginAttribute>());
        var id = about.Values["id"];
        if (string.IsNullOrWhiteSpace(id)) throw new PluginCardException(dll, $"{marked.Name} has no id in its [EditorPlugin]");
        PluginVersion Version(string text)
        {
            try { return PluginVersion.Parse(text); }
            catch (FormatException error) { throw new PluginCardException(dll, error.Message); }
        }
        Dictionary<string, PluginVersion> Versions<TAttribute>() where TAttribute : Attribute
        {
            var versions = new Dictionary<string, PluginVersion>();
            foreach (var attribute in said.Where(attribute => attribute.Is<TAttribute>())) versions[attribute.Values["plugin"]] = Version(attribute.Values["version"]);
            return versions;
        }
        return new PluginCard
        {
            Id = id,
            Title = about.Values.GetValueOrDefault("title", id),
            Author = about.Values.GetValueOrDefault("author", ""),
            Version = Version(about.Values.GetValueOrDefault("version", PluginCard.FirstVersion)),
            EditorApi = about.Values.TryGetValue("editorApi", out var api) ? Version(api) : null,
            Dll = Path.GetFileName(dll),
            Start = marked.Overrides<EditorPlugin>(nameof(EditorPlugin.Start)) ? marked.Name : null,
            Needs = Versions<NeedsAttribute>(),
            WorksWith = Versions<WorksWithAttribute>(),
            StandsInFor = Versions<StandsInForAttribute>(),
            Hides = [.. said.Where(attribute => attribute.Is<HidesAttribute>()).Select(attribute => attribute.Values["row"])],
            Natives = [.. plugin.NativeLibraries.Where(library => File.Exists(Path.Combine(folder, library)))],
            Rows = [.. rows.Select(row => Row(id, row.Class, row.Method, row.Mark, row.All))],
            Words = Directory.Exists(Path.Combine(folder, WordsFolder)) ? WordsFolder : null,
            Folder = folder,
        }.Checked(dll);
    }

    private static RowCard Row(string plugin, CodeClass type, string? method, CodeAttribute mark, CodeAttribute[] all)
    {
        var kind = RowAttribute.KindOf(mark.Class.ShortName);
        var values = new Dictionary<string, string>(mark.Values);
        if (!values.Remove("id", out var id) || id.Length == 0) id = Names.WithDashes(method ?? type.ShortName);
        if (mark.Is<ServiceAttribute>()) values.TryAdd(ServiceAttribute.GivesValue, type.Name);
        return new(kind, RowCard.FullId(plugin, id), method is null ? type.Name : type.Name + "." + method, values, Target<ReplacesAttribute>(), Target<WrapsAttribute>());

        string? Target<TAttribute>() where TAttribute : Attribute => all.FirstOrDefault(attribute => attribute.Is<TAttribute>())?.Values["row"];
    }

    private static string[] DllsBeside(string file) => Path.GetDirectoryName(file) is { Length: > 0 } folder ? Directory.GetFiles(folder, "*.dll") : [];
}
