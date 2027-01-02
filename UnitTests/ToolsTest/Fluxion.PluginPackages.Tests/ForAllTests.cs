// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;
using static Fluxion.PluginPackages.Tests.Trial;

namespace Fluxion.PluginPackages.Tests;

/// <summary>Plugins for all projects, and which of them may run.</summary>
internal static class ForAllTests
{
    private const string Dll = "Acme.Talk.Editor.dll";

    /// <summary>A plugin given out compiled, with a half for the editor; the DLLs are only said to be some.</summary>
    private static string Compiled(string version, string code = "code", string author = "Acme")
    {
        var folder = NewFolder("given out");
        Write(folder, "package.json", $$"""{ "fluxion_package": 1, "id": "acme.talk", "name": "Talk", "version": "{{version}}", "author": "{{author}}" }""");
        Write(folder, "LICENSE", "Do as you like.\n");
        Write(folder, "Engine/acme.talk.dll", "for the game");
        Write(folder, "Editor/" + PluginCard.FileName, $$"""{ "id": "acme.talk.editor", "title": "Talk", "author": "{{author}}", "version": "{{version}}", "dll": "{{Dll}}" }""");
        Write(folder, "Editor/" + Dll, code);
        Write(folder, "Editor/words/en.json", "{ }");
        Write(folder, "Source/Editor/Talk.cs", "// to read");
        return folder;
    }

    private static string[] FilesIn(string folder) => [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    public static void AreInstalledAndRemoved()
    {
        var folder = Path.Combine(NewFolder("user"), "Plugins");
        var plugins = new PluginsForAll(folder);
        Check(plugins.All.Count == 0, "none at first, and no folder is needed for that");
        using (var package = PluginPackage.Open(Compiled("1.2.0")))
            Check(plugins.Put(package) == Path.Combine(folder, "acme.talk", "1.2.0"), "it lies by its id and version");
        string[] there = ["Acme.Talk.Editor.dll", "LICENSE", "editor-plugin.json", "installed.json", "package.json", "words/en.json"];
        Check(FilesIn(Path.Combine(folder, "acme.talk", "1.2.0")).SequenceEqual(there), "the half for the editor with its license, and nothing for the game: " + string.Join(", ", FilesIn(folder)));
        Check(PluginHost.Look(new() { Folders = [new(folder, FromSource: true, Ours: false, IsAsked: true)] }).States["acme.talk.editor"].Status == PluginStatus.NotTrusted, "the editor finds it there");

        using (var package = PluginPackage.Open(Compiled("1.3.0"))) plugins.Put(package);
        Check(plugins.All is [{ Id: "acme.talk", Note.Version: "1.3.0" }], "a newer version is the only one listed");
        Check(Directory.GetDirectories(Path.Combine(folder, "acme.talk")).Length == 1, "and the only one there");
        plugins.Remove("acme.talk");
        Check(FilesIn(folder).Length == 0 && Directory.GetDirectories(folder).Length == 0, "nothing is left of it");
        Refused(() => plugins.Remove("acme.talk"), "one that is not there");
        using var source = PluginPackage.Open(Plugin().Folder);
        Check(!PluginsForAll.Takes(source), "one whose half for the editor is source has nothing for all projects");
    }

    public static void RunOnceTrusted()
    {
        var user = NewFolder("user");
        var trust = new PluginTrust(Path.Combine(user, "trusted-plugins.json"));
        PluginCard CardIn(string folder) => PluginCard.Read(Path.Combine(folder, "Editor", PluginCard.FileName));
        var first = Compiled("1.0.0");
        Check(!trust.Allows(CardIn(first)), "nobody said anything of it");
        trust.Allow(Path.Combine(first, "Editor"), "Talk by Acme");
        Check(trust.Allows(CardIn(first)) && new PluginTrust(Path.Combine(user, "trusted-plugins.json")).Allows(CardIn(first)), "it was trusted, and that is kept");
        Check(trust.Allows(CardIn(Compiled("1.0.0"))), "the same code at another place is the same plugin");
        Check(!trust.Allows(CardIn(Compiled("1.0.0", code: "other code"))), "one that calls itself the same and holds another code is not");
        Check(trust.Allows(CardIn(first) with { Dll = null }), "one without code need not be trusted");

        Check(!trust.AllowsLater("acme.talk", "Acme", "nuget.org"), "later versions were not meant");
        trust.AllowLater("acme.talk", "Acme", "nuget.org");
        Check(trust.AllowsLater("acme.talk", "Acme", "nuget.org"), "until they are");
        Check(!trust.AllowsLater("acme.talk", "Somebody", "nuget.org") && !trust.AllowsLater("acme.talk", "Acme", "elsewhere"), "another author or source is asked about again");
        File.WriteAllText(Path.Combine(user, "trusted-plugins.json"), "{ not whole");
        Check(!trust.Allows(CardIn(first)), "a file that cannot be read trusts nobody");
    }
}
