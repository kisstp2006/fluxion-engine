// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>Marks a plugin's one class. The build writes what this and the other attributes say into the plugin's card, so
/// that a program knows what the plugin gives before it loads any of its code.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EditorPluginAttribute(string id) : Attribute
{
    /// <summary>The plugin's name for programs and files, as <c>acme.dialogue</c>. It never changes.</summary>
    public string Id { get; } = id;

    /// <summary>The plugin's name for people.</summary>
    public string? Title { get; set; }

    public string Version { get; set; } = PluginCard.FirstVersion;

    public string? Author { get; set; }

    /// <summary>The version of the program's public library it was written against.</summary>
    public string? EditorApi { get; set; }
}

/// <summary>The plugin is off without that other one, of this version or a later one that breaks nothing.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class NeedsAttribute(string plugin, string version) : Attribute
{
    public string Plugin { get; } = plugin;
    public string Version { get; } = version;
}

/// <summary>The plugin starts after that other one where that is there, and does without it where it is not.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class WorksWithAttribute(string plugin, string version) : Attribute
{
    public string Plugin { get; } = plugin;
    public string Version { get; } = version;
}

/// <summary>The plugin takes the whole place of that other one, and does for those that need this version of it.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class StandsInForAttribute(string plugin, string version) : Attribute
{
    public string Plugin { get; } = plugin;
    public string Version { get; } = version;
}

/// <summary>On the plugin's class: that row or service of another plugin is not shown or given while this one is on.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class HidesAttribute(string row) : Attribute
{
    public string Row { get; } = row;
}

/// <summary>On a row or service: it takes the place of that one, whose id leads here from then on.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class ReplacesAttribute(string row) : Attribute
{
    public string Row { get; } = row;
}

/// <summary>On a row or service: it is put round that one, which its constructor is handed. For a method it is the
/// constructor of its class, <c>class Logged(Action inner)</c>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public sealed class WrapsAttribute(string row) : Attribute
{
    public string Row { get; } = row;
}

/// <summary>Marks something a plugin gives: a row in the list of all things of its kind. A kind is a class derived from
/// this one, <c>PanelAttribute</c> for "panel", whose further properties and constructor parameters become the row's
/// values. A kind whose constructor takes no id calls its rows after the class they are on.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false)]
public abstract class RowAttribute(string id) : Attribute
{
    /// <summary>The row's name within its plugin; the plugin's id is put in front of it.</summary>
    public string Id { get; } = id;
    public string? Title { get; set; }
    public string? Icon { get; set; }
    /// <summary>Rows of a kind are listed by this, lowest first, then as their plugins are ordered. One that says none stands first
    /// where it comes with the program, and after all others where it does not.</summary>
    public int Order { get; set; }

    /// <summary>What a kind is called on the cards: its class's name without "Attribute", begun small.</summary>
    internal static string KindOf(string className) => Names.StartSmall(className.EndsWith(nameof(Attribute), StringComparison.Ordinal)
        ? className[..^nameof(Attribute).Length] : className);

    internal static string KindOf<TKind>() where TKind : RowAttribute => Known<TKind>.Kind;

    /// <summary>The kind of an attribute's class, worked out once.</summary>
    private static class Known<TKind> where TKind : RowAttribute
    {
        public static readonly string Kind = KindOf(typeof(TKind).Name);
    }
}

/// <summary>Marks an object that a plugin shares with all others. It is made when it is first asked for, and asked for by
/// <paramref name="gives"/>, or by its own class where that is left out.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ServiceAttribute(Type? gives = null) : RowAttribute("")
{
    internal const string Kind = "service", GivesValue = "gives";

    public Type? Gives { get; } = gives;
}

/// <summary>On any class of a plugin: a language that it brings words in, for its own texts or those of any other plugin.
/// <code>[Words("german", "de", Title = "Deutsch")]</code> The title is the language's own name for itself, by which it is chosen.</summary>
/// <param name="language">Its short name, as "de".</param>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = true)]
public sealed class WordsAttribute(string id, string language) : RowAttribute(id)
{
    public string Language { get; } = language;
    /// <summary>The folder beside the card with a file for each plugin, called after its id: <c>fluxion.tree.json</c>. It is called after the
    /// language where this is left out.</summary>
    public string? Folder { get; set; }
}
