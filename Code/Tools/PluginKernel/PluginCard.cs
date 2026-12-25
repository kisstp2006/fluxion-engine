// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Fluxion.Plugins.Kernel;

/// <summary>What a plugin is, gives and needs, as its file says it: enough to list and order it without its code. A
/// plugin that has no code, as a theme or a translation, is only this and its files.</summary>
public sealed record PluginCard
{
    public const string FileName = "editor-plugin.json";
    internal const string FirstVersion = "1.0.0";

    public required string Id { get; init; }
    /// <summary>Its name for people; its id where it has no other.</summary>
    public string Title { get => field ?? Id; init; }
    public string Author { get; init; } = "";
    public PluginVersion Version { get; init; } = PluginVersion.Parse(FirstVersion);
    /// <summary>The version of the program's public library it was written against; null where it says none.</summary>
    public PluginVersion? EditorApi { get; init; }
    /// <summary>Its code, beside the card; null for a plugin without any.</summary>
    public string? Dll { get; init; }
    /// <summary>The class to start the plugin with; null where nothing is to be done at the start, and its code is not
    /// loaded before something of it is asked for.</summary>
    public string? Start { get; init; }
    public IReadOnlyDictionary<string, PluginVersion> Needs { get; init; } = NoVersions;
    public IReadOnlyDictionary<string, PluginVersion> WorksWith { get; init; } = NoVersions;
    public IReadOnlyDictionary<string, PluginVersion> StandsInFor { get; init; } = NoVersions;
    /// <summary>The rows of other plugins that are not shown while this one is on.</summary>
    public IReadOnlyList<string> Hides { get; init; } = [];
    /// <summary>The libraries of machine code its DLL calls, beside the card.</summary>
    public IReadOnlyList<string> Natives { get; init; } = [];
    public IReadOnlyList<RowCard> Rows { get; init; } = [];
    /// <summary>The folder of its texts, beside the card.</summary>
    public string? Words { get; init; }
    /// <summary>Where the card and its files are. Not written: it is where the file was read from.</summary>
    public string Folder { get; init; } = "";
    /// <summary>The place it was found in. Not written: a card cannot say of itself that it is one of ours.</summary>
    public PluginFolder? Place { get; init; }

    private static readonly IReadOnlyDictionary<string, PluginVersion> NoVersions = new Dictionary<string, PluginVersion>();

    public static PluginCard Read(string file) => JsonFile.Read(file, root => From(root) with { Folder = FolderOf(file) }).Checked(file);

    public void Write(string file) => File.WriteAllText(file, Json());

    internal static string FolderOf(string file) => Path.GetDirectoryName(Path.GetFullPath(file))!;

    /// <summary>Two cards are equal where they say the same and lie in the same folder.</summary>
    public bool Equals(PluginCard? other) => 
        ReferenceEquals(this, other) || other is not null && Id == other.Id && Folder == other.Folder && Json() == other.Json();

    public override int GetHashCode() => HashCode.Combine(Id, Folder);

    /// <summary>The card itself, or an exception that says what is wrong in it.</summary>
    internal PluginCard Checked(string file)
    {
        var typeById = new Dictionary<string, string>();
        foreach (var row in Rows)
        {
            if (!typeById.TryAdd(row.Id, row.Type)) throw new PluginCardException(file, $"two rows have the id {row.Id}: {typeById[row.Id]} and {row.Type}");
            if (row is { Kind: ServiceAttribute.Kind, Type: "" }) throw new PluginCardException(file, $"{row.Id} is a service and has no type");
            if (row is { Replaces: not null, Wraps: not null }) throw new PluginCardException(file, $"{row.Id} both replaces a row and wraps one; it can do only one of them");
            if (row.Values.Keys.FirstOrDefault(RowCard.OwnKeys.Contains) is { } taken) throw new PluginCardException(file, $"{row.Id} has a value called {taken}, which means something else on a card");
        }
        return this;
    }

    private static PluginCard From(JsonElement root)
    {
        // Looked for first, as the ids of the rows begin with it.
        var id = JsonFile.Members(root, "a card").FirstOrDefault(member => member.NameEquals("id")) is { Value.ValueKind: not JsonValueKind.Undefined } found
            ? JsonFile.Text(found.Value, "id") : "";
        if (string.IsNullOrWhiteSpace(id)) throw new FormatException("a card needs an id");
        var card = new PluginCard { Id = id };
        foreach (var member in root.EnumerateObject())
        {
            var (name, value) = (member.Name, member.Value);
            card = name switch
            {
                "title" => card with { Title = JsonFile.Text(value, name) },
                "author" => card with { Author = JsonFile.Text(value, name) },
                "version" => card with { Version = PluginVersion.Parse(JsonFile.Text(value, name)) },
                "editorApi" => card with { EditorApi = PluginVersion.Parse(JsonFile.Text(value, name)) },
                "dll" => card with { Dll = JsonFile.Text(value, name) },
                "start" => card with { Start = JsonFile.Text(value, name) },
                "needs" => card with { Needs = Versions(value, name) },
                "worksWith" => card with { WorksWith = Versions(value, name) },
                "standsInFor" => card with { StandsInFor = Versions(value, name) },
                "hides" => card with { Hides = Texts(value, name) },
                "natives" => card with { Natives = Texts(value, name) },
                "words" => card with { Words = JsonFile.Text(value, name) },
                "rows" => card with { Rows = [.. JsonFile.Items(value, name).Select(row => RowCard.From(row, id))] },
                // Something a later version of the program knows.
                _ => card,
            };
        }
        return card;
    }

    private static Dictionary<string, PluginVersion> Versions(JsonElement element, string name)
    {
        var versions = new Dictionary<string, PluginVersion>();
        foreach (var member in JsonFile.Members(element, name)) versions[member.Name] = PluginVersion.Parse(JsonFile.Text(member.Value, member.Name));
        return versions;
    }

    private static string[] Texts(JsonElement element, string name) => [.. JsonFile.Items(element, name).Select(item => JsonFile.Text(item, "each of " + name))];

    /// <summary>The card as its file holds it; what is empty is left out.</summary>
    private string Json()
    {
        using var bytes = new MemoryStream();
        using (var writer = new Utf8JsonWriter(bytes, new() { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            void Text(string name, string? text)
            {
                if (!string.IsNullOrEmpty(text)) writer.WriteString(name, text);
            }
            void Texts(string name, IReadOnlyList<string> texts)
            {
                if (texts.Count == 0) return;
                writer.WriteStartArray(name);
                foreach (var text in texts) writer.WriteStringValue(text);
                writer.WriteEndArray();
            }
            void Versions(string name, IReadOnlyDictionary<string, PluginVersion> versions)
            {
                if (versions.Count == 0) return;
                writer.WriteStartObject(name);
                foreach (var (plugin, version) in versions.OrderBy(each => each.Key, StringComparer.Ordinal)) writer.WriteString(plugin, version.ToString());
                writer.WriteEndObject();
            }
            writer.WriteStartObject();
            Text("id", Id);
            Text("version", Version.ToString());
            Text("title", Title);
            Text("author", Author);
            Text("editorApi", EditorApi?.ToString());
            Text("dll", Dll);
            Text("start", Start);
            Versions("needs", Needs);
            Versions("worksWith", WorksWith);
            Versions("standsInFor", StandsInFor);
            Texts("hides", Hides);
            Texts("natives", Natives);
            Text("words", Words);
            if (Rows.Count > 0)
            {
                writer.WriteStartArray("rows");
                foreach (var row in Rows) row.Write(writer);
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(bytes.ToArray()) + "\n";
    }
}

/// <summary>One thing a plugin gives: a panel, a command, a service.</summary>
/// <param name="Kind">What sort of thing it is, as "panel".</param>
/// <param name="Id">Its name everywhere; the plugin's id is its beginning.</param>
/// <param name="Type">The class that makes it, or the class and method that it calls; empty for a row that is only data.</param>
/// <param name="Values">All else it says of itself, as its title and icon.</param>
/// <param name="Replaces">The row whose place it takes.</param>
/// <param name="Wraps">The row it is put round.</param>
public sealed record RowCard(string Kind, string Id, string Type, IReadOnlyDictionary<string, string> Values, string? Replaces, string? Wraps)
{
    /// <summary>What the card itself says of a row; no value may be called so.</summary>
    internal static readonly string[] OwnKeys = ["kind", "id", "type", "replaces", "wraps"];

    /// <summary>For a service: the class or interface it is asked for by.</summary>
    internal string? Gives => Values.GetValueOrDefault(ServiceAttribute.GivesValue);

    private const string OrderValue = "order";
    /// <summary>The place of a row that came with no plugin of the program's and says none.</summary>
    private const int LastPlace = 1_000_000;

    /// <summary>The row with a place after all that say theirs, unless it says one: what a plugin adds is not to come before what the program
    /// has, nor to be the usual choice, without having asked for it.</summary>
    internal RowCard WithPlace() => Values.ContainsKey(OrderValue) ? this : this with { Values = new Dictionary<string, string>(Values) { [OrderValue] = LastPlace.ToString(CultureInfo.InvariantCulture) } };

    internal static RowCard From(JsonElement element, string plugin)
    {
        string? kind = null, id = null, type = null, replaces = null, wraps = null;
        var values = new Dictionary<string, string>();
        foreach (var member in JsonFile.Members(element, "a row"))
        {
            var (name, value) = (member.Name, member.Value);
            switch (name)
            {
                case "kind": kind = JsonFile.Text(value, name); break;
                case "id": id = JsonFile.Text(value, name); break;
                case "type": type = JsonFile.Text(value, name); break;
                case "replaces": replaces = JsonFile.Text(value, name); break;
                case "wraps": wraps = JsonFile.Text(value, name); break;
                default: values[name] = value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText(); break;
            }
        }
        if (string.IsNullOrEmpty(kind)) throw new FormatException("a row needs a kind");
        return new(kind, FullId(plugin, string.IsNullOrEmpty(id) ? kind : id), type ?? "", values, replaces, wraps);
    }

    /// <summary>The id with its plugin's in front, so that a file that names a row always names its plugin.</summary>
    internal static string FullId(string plugin, string id) =>
        plugin.Length == 0 || id.StartsWith(plugin + ".", StringComparison.Ordinal) ? id : plugin + "." + id;

    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteString("kind", Kind);
        writer.WriteString("id", Id);
        if (Type.Length > 0) writer.WriteString("type", Type);
        if (Replaces is not null) writer.WriteString("replaces", Replaces);
        if (Wraps is not null) writer.WriteString("wraps", Wraps);
        foreach (var (name, value) in Values) writer.WriteString(name, value);
        writer.WriteEndObject();
    }
}

/// <summary>A card, or another file of a plugin, that cannot be read or made: which file, and what is wrong in it.</summary>
public sealed class PluginCardException(string file, string message) : FormatException($"{file}: {message}")
{
    public string File { get; } = file;
}
