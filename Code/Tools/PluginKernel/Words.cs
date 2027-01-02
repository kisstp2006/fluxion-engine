// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Fluxion.Plugins.Kernel;

/// <summary>The texts of the plugins in one language, by their ids. A text missing in the language is shown in English, and
/// one that is nowhere as its id, so that nothing is ever blank.</summary>
/// <remarks>A plugin's file, <c>words/en.json</c>, names its texts without the plugin's id. A translation is a row of the
/// kind "words" with a language and a folder, in which each file is called after the plugin whose texts it has. A plugin that
/// is not on has its titles all the same: by them a person is told what is off.</remarks>
public sealed class Words
{
    private const string English = "en", FileEnd = ".json", RowKind = "words", Title = "title", TitleEnd = "." + Title, Count = "count";

    /// <summary>A text by its forms; one that has no number in it has only <see cref="PluralRules.Other"/>.</summary>
    private sealed record Word(string Language, IReadOnlyDictionary<string, string> Forms)
    {
        /// <summary>What is said where nothing is counted.</summary>
        public string Usual { get; } = Forms[PluralRules.Other];
    }

    private readonly PluginOrder _order;
    private readonly string? _usersFile;
    private readonly List<PluginProblem> _problems = [];
    private readonly Dictionary<string, Word> _words;
    private readonly Dictionary<string, Word> _english;

    private Words(PluginOrder order, string language, string? usersFile)
    {
        (_order, Language, _usersFile) = (order, language, usersFile);
        _english = InEnglish();
        _words = In(language);
    }

    /// <summary>Reads the words of the plugins that are on, and the titles of the others.</summary>
    /// <param name="usersFile">Words of the user's own, by their whole ids, which win over all others.</param>
    public static Words Of(PluginOrder order, string language, string? usersFile) => new(order, language, usersFile);

    /// <summary>The language that is asked for, as <c>en</c>: what is missing in it is in English.</summary>
    public string Language { get; }

    /// <summary>The files that could not be read. Their texts are taken from what comes after them.</summary>
    public IReadOnlyList<PluginProblem> Problems => _problems;

    /// <summary>A text as it stands in its file, the same object each time: asking for it costs nothing worth a thought.</summary>
    public string this[string id] => WordOf(id)?.Usual ?? id;

    private Word? WordOf(string id) => _words.GetValueOrDefault(id) ?? _english.GetValueOrDefault(id);

    /// <summary>A text with values put in where it names them in braces. The one called "count" also chooses the form: one
    /// file, two files. A name without a value stays as it is, to be seen and mended.</summary>
    public string Say(string id, params ReadOnlySpan<(string Name, object Value)> values)
    {
        if (WordOf(id) is not { } word) return id;
        if (values.Length == 0) return word.Usual;
        var form = PluralRules.Other;
        foreach (var (name, value) in values)
            if (name == Count) form = PluralRules.Form(word.Language, Convert.ToDouble(value, CultureInfo.InvariantCulture));
        var text = new StringBuilder(word.Forms.GetValueOrDefault(form) ?? word.Usual);
        foreach (var (name, value) in values) text.Replace("{" + name + "}", Convert.ToString(value, CultureInfo.InvariantCulture));
        return text.ToString();
    }

    /// <summary>The ids that have a text in English and none in a language, for whoever translates.</summary>
    public IReadOnlyList<string> Missing(string language)
    {
        var there = language == Language ? _words : In(language);
        return [.. _english.Keys.Where(id => !there.ContainsKey(id)).Order(StringComparer.Ordinal)];
    }

    /// <summary>What a language has without help from English: the first to have a text wins.</summary>
    private Dictionary<string, Word> In(string language)
    {
        var words = new Dictionary<string, Word>();
        if (_usersFile is not null && File.Exists(_usersFile)) Read(words, _usersFile, language, "", "");
        foreach (var card in _order.Started)
            foreach (var row in card.Rows.Where(row => row.Kind == RowKind && row.Values.GetValueOrDefault("language") == language))
            {
                var folder = Path.Combine(card.Folder, row.Values.GetValueOrDefault("folder", language));
                foreach (var translated in AllCards)
                    if (Path.Combine(folder, translated.Id + FileEnd) is var file && File.Exists(file)) Read(words, file, language, card.Id, translated.Id);
            }
        ReadOwn(words, language);
        return words;
    }

    private IEnumerable<PluginCard> AllCards => _order.Started.Concat(_order.LeftOut);

    private Dictionary<string, Word> InEnglish()
    {
        var words = new Dictionary<string, Word>();
        ReadOwn(words, English);
        // What a plugin's attributes say is English too, until a file says otherwise.
        foreach (var card in AllCards)
        {
            words.TryAdd(card.Id + TitleEnd, Plain(English, card.Title));
            foreach (var row in card.Rows)
                if (row.Values.TryGetValue(Title, out var title)) words.TryAdd(row.Id + TitleEnd, Plain(English, title));
        }
        return words;
    }

    private void ReadOwn(Dictionary<string, Word> words, string language)
    {
        foreach (var card in AllCards)
            if (card.Words is not null && Path.Combine(card.Folder, card.Words, language + FileEnd) is var file && File.Exists(file)) Read(words, file, language, card.Id, card.Id);
    }

    /// <param name="from">The plugin whose file it is.</param>
    /// <param name="of">The plugin whose texts are in it.</param>
    private void Read(Dictionary<string, Word> words, string file, string language, string from, string of)
    {
        var isOn = !_order.LeftOut.Any(card => card.Id == of);
        try
        {
            // First all, then taken: nothing of a file that is broken further down is used.
            foreach (var (id, word) in JsonFile.Read(file, root => JsonFile.Members(root, "a file of words").Select(member => (member.Name, Of(language, member))).ToArray()))
                if (RowCard.FullId(of, id) is var fullId && (isOn || fullId.EndsWith(TitleEnd, StringComparison.Ordinal))) words.TryAdd(fullId, word);
        }
        catch (Exception error) when (error is PluginCardException or IOException or UnauthorizedAccessException)
        {
            if (isOn && !_problems.Any(problem => problem.Fault.Message == error.Message)) _problems.Add(new(from, "reading its words", error, 1));
        }
    }

    private static Word Of(string language, JsonProperty member)
    {
        if (member.Value.ValueKind == JsonValueKind.String) return Plain(language, member.Value.GetString()!);
        var forms = new Dictionary<string, string>();
        foreach (var form in JsonFile.Members(member.Value, member.Name + ", where it is no text,")) forms[form.Name] = JsonFile.Text(form.Value, form.Name);
        return forms.ContainsKey(PluralRules.Other) ? new Word(language, forms) : throw new FormatException($"{member.Name} needs a form \"{PluralRules.Other}\"");
    }

    private static Word Plain(string language, string text) => new(language, new Dictionary<string, string> { [PluralRules.Other] = text });
}
