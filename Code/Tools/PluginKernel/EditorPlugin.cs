// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>A plugin's one class, marked with <see cref="EditorPluginAttribute"/>. Most plugins leave it empty: what they
/// give is marked with attributes, and their code is loaded when it is first asked for.</summary>
public abstract class EditorPlugin
{
    /// <summary>For what no attribute says. Overriding it has the plugin's code loaded at every start.</summary>
    public virtual void Start(IEditorContext editor) { }
}
