// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using Fluxion.Core.Assets;
using Fluxion.Id;

namespace Fluxion.PluginPackages.Tests;

/// <summary>Folders with made-up projects and plugins, and what is expected of them.</summary>
internal static class Trial
{
    private static readonly string Root = Directory.CreateTempSubdirectory("Fluxion plugins ").FullName;
    private static int _folders;

    public static int Checks { get; private set; }

    public static void Check(bool isSo, string what)
    {
        if (!isSo) throw new InvalidOperationException(what);
        Checks++;
    }

    public static string Refused(Action act, string what)
    {
        try { act(); }
        catch (PackageException refused)
        {
            Checks++;
            return refused.Message;
        }
        throw new InvalidOperationException($"not refused: {what}");
    }

    public static void Clean() => Directory.Delete(Root, recursive: true);

    public static string Packed(string folder) => new PluginPacker(folder).Pack(NewFolder("out"));

    public static string NewFolder(string name) => Directory.CreateDirectory(Path.Combine(Root, $"{++_folders} {name}")).FullName;

    public static void Write(string folder, string path, string text)
    {
        var file = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    public static AssetId WriteAsset(string folder, string path, string text, AssetId? id = null)
    {
        var made = id ?? new AssetId(Uuid.Random());
        Write(folder, path, text);
        Write(folder, path + AssetDatabase.UidExtension, made + "\n");
        return made;
    }

    /// <summary>A project that names its plugins, with one of its own.</summary>
    public static string Project()
    {
        var project = NewFolder("project");
        Write(project, "project.fluxion", "{\n  \"version\": 2,\n  \"application\": { \"name\": \"Mine\" },\n  \"plugins\": { \"enabled\": [\"Renderer2D\", \"Own\"] }\n}\n");
        Write(project, "Plugins/Plugins.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        Write(project, "Plugins/Own/OwnPlugin.cs", "namespace Mine.Plugins.Own;\n");
        WriteAsset(project, "Assets/mine.png", "a picture");
        return project;
    }

    /// <summary>A plugin with both halves, a scene that names a model, and a license.</summary>
    public static (string Folder, AssetId Model, AssetId Scene) Plugin()
    {
        var folder = Path.Combine(NewFolder("author"), "Plugins", "Dialogue");
        Write(folder, "package.json", "{ \"fluxion_package\": 1, \"id\": \"acme.dialogue\", \"author\": \"Acme\", \"license\": \"MIT\" }");
        Write(folder, "LICENSE", "Do as you like.\n");
        Write(folder, "Engine/DialoguePlugin.cs", """
            namespace Acme.Game.Plugins.Dialogue;

            /// <summary>People talk.</summary>
            [Plugin("Dialogue", Version = "1.2.0", Description = "People \"talk\".", MinimumEngine = "1.0")]
            public sealed class DialoguePlugin : GamePlugin;
            """);
        Write(folder, "Editor/Dialogue.Editor.csproj", "<Project />");
        Write(folder, "Editor/DialogueEditor.cs", "namespace Acme.Dialogue.Editor;\n");
        Write(folder, "Editor/bin/Release/made.dll", "made");
        var model = WriteAsset(folder, "Assets/door.glb", "a door");
        Write(folder, "Assets/door.glb.import", "{ }");
        var scene = WriteAsset(folder, "Example/talk.json", $"{{ \"model\": \"{model}\" }}");
        return (folder, model, scene);
    }

    /// <summary>Every file of a folder with what is in it, but for what Fluxion keeps for itself.</summary>
    public static IReadOnlyList<string> Everything(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Where(path => !Path.GetRelativePath(folder, path).StartsWith(".fluxion", StringComparison.Ordinal)).Order(StringComparer.Ordinal)
            .Select(path => Path.GetRelativePath(folder, path) + (File.Exists(path) ? " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))) : ""))];
}
