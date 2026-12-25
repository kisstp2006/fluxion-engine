// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>What a plugin is handed: the way to all that the others give. What it takes, adds and starts here is its own
/// and goes with it when it is switched off, so there is nothing to undo by hand.</summary>
public interface IEditorContext
{
    /// <summary>The plugin this one was handed to; empty for the program itself.</summary>
    string PluginId { get; }

    /// <summary>All rows of a kind, <c>Rows&lt;PanelAttribute&gt;()</c>, from the cards: no code is loaded for it. A row
    /// that another replaces is not among them, nor is one that is hidden or only wraps another.</summary>
    IEnumerable<PluginRow> Rows<TKind>() where TKind : RowAttribute;

    /// <summary>The row an id leads to, which is another one where that took its place; null where there is none.</summary>
    PluginRow? FindRow(string id);

    /// <summary>Makes what a row is of: an object of its class, with all rows round it that wrap it, or, for a row on a
    /// method, a delegate that calls it. Null where its plugin fails at it: that is then off and listed among the
    /// problems, and only it. Null too where it is no <typeparamref name="T"/>, which is a problem of the one that
    /// asks.</summary>
    T? Make<T>(PluginRow row) where T : class;

    /// <summary>The shared object that a plugin gives as <typeparamref name="T"/>. Throws where none does.</summary>
    T Service<T>() where T : class;

    /// <summary>As <see cref="Service{T}"/>, but null where no plugin gives it. Asked for while the plugin is started or something of it
    /// is made, the answer is taken to be kept, and the plugin is started anew once it would be another. At any other time ask each time, and
    /// keep nothing.</summary>
    T? FindService<T>() where T : class;

    /// <summary>Has a thing let go of with the plugin; disposing what is returned does it before.</summary>
    IDisposable Own(IDisposable thing);

    /// <summary>Has something undone with the plugin, as <c>editor.Own(() => clock.Ticked -= Draw)</c>.</summary>
    void Own(Action undo);

    /// <summary>Adds a row that is only known while running; disposing what is returned takes it away before the plugin
    /// goes. With the kind "service" it is given as every class and interface it is.</summary>
    IDisposable Add(string kind, string id, object made);

    /// <summary>Does something on the window's thread once all plugins are started and the window is there, as making a service that is to
    /// watch from the start on. It is not done where the plugin has gone by then, and where nobody gives what is asked for in it the plugin
    /// waits, as it would at its start.</summary>
    void WhenReady(Action act) => throw new NotSupportedException();

    /// <summary>Runs long work beside the window. It is cancelled when the plugin goes, and is to stop soon then.</summary>
    Task Run(string title, Func<CancellationToken, Task> work);
}

/// <summary>A row of the list of all that plugins give, and whose it is.</summary>
public sealed record PluginRow(string PluginId, RowCard Card);
