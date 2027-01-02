// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Project;

/// <summary>What lies where in a plugin that is given from game to game. It has a folder of its own among a project's plugins: <c>Plugins/Dialogue/Engine/Talk.cs</c>.</summary>
public static class PluginParts
{
    /// <summary>Its half that runs in the game, as source or as DLLs.</summary>
    public const string Engine = "Engine";
    /// <summary>Its half that runs in the editor, which is a C# project of its own.</summary>
    public const string Editor = "Editor";
    /// <summary>What its DLLs were made of, to be read.</summary>
    public const string Source = "Source";
    /// <summary>A scene or more that show how it is used.</summary>
    public const string Example = "Example";

    /// <summary>The part of its plugin that a file is in; null for one beside the parts, and for one of no such plugin.</summary>
    /// <param name="path">From the project's folder, with <c>/</c> between the names.</param>
    public static string? Of(string path) => path.Split('/') is [ProjectTemplate.PluginsFolder, _, var part, _, ..] ? part : null;

    /// <summary>Whether a game has any use for a file of its project: it has none for a plugin's half for the editor, nor for the source of what came compiled.</summary>
    /// <param name="path">As for <see cref="Of"/>.</param>
    public static bool IsForGame(string path) => Of(path) is not (Editor or Source);
}
