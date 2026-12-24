// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.SceneText;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion scene</c>: looks into a scene file and changes one value in it, leaving every other byte as it is.</summary>
static class SceneCommand
{
    private const string ListUsage = "fluxion scene list <file>";
    private const string SetUsage = "fluxion scene set <file> <entity> <part/field> <json>";
    /// <summary>Where a project keeps the versions of a scene before it was saved.</summary>
    private const string OlderFolder = ".fluxion/older";

    public const string Usage = ListUsage + "\n       " + SetUsage;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        try
        {
            switch (arguments)
            {
                case ["--help" or "-h"]:
                    Console.WriteLine("usage: " + Usage);
                    Console.WriteLine("List a scene's entities, or give one of them a value: SpotLight3D/intensity 900, or name '\"Lamp\"'.");
                    Console.WriteLine("The entity is its UUID, its name, or a path of names such as Room/Lamp.");
                    return 0;
                case ["list", var path]:
                    return List(SceneFile.Open(path));
                case ["set", var path, var entity, var place, var json]:
                    return Set(SceneFile.Open(path), entity, place, json);
                default:
                    Console.Error.WriteLine("usage: " + Usage);
                    return 2;
            }
        }
        catch (SceneTextException wrong)
        {
            Console.Error.WriteLine(wrong.Message);
            return 1;
        }
    }

    private static int List(SceneFile file)
    {
        foreach (var entity in file.Entities) Console.WriteLine($"{entity.Key}  {file.PathOf(entity)}  {string.Join(' ', entity.Parts)}");
        return 0;
    }

    private static int Set(SceneFile file, string name, string place, string json)
    {
        var named = Guid.TryParse(name, out var key) && file.Find(key) is { } known ? [known] : file.Named(name);
        if (named.Count != 1)
        {
            Console.Error.WriteLine(named.Count == 0 ? $"{file.Name} has no entity {name}" : $"{file.Name} has {named.Count} entities {name}, and nothing is changed. Name one by its UUID or its path:");
            foreach (var each in named) Console.Error.WriteLine($"{each.Key}  {file.PathOf(each)}");
            return 1;
        }
        var entity = named[0];
        var before = entity.Json(place) ?? "nothing";
        using var edit = file.Edit($"set {place}");
        edit.Set(entity.Key, place, json);
        if (edit.Commit() is null)
        {
            Console.WriteLine($"{file.PathOf(entity)} {place} is {before} already");
            return 0;
        }
        SceneSaver.Save(file, file.Name, OlderVersionsOf(file.Name));
        Console.WriteLine($"{file.PathOf(entity)} {place}: {before} -> {entity.Json(place)}");
        return 0;
    }

    /// <summary>The folder for a scene's versions before: in its project, or null when it is in none.</summary>
    private static string? OlderVersionsOf(string path)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        for (var project = folder; project is not null; project = Path.GetDirectoryName(project))
            if (File.Exists(Path.Combine(project, ProjectFile.FileName))) return Path.Combine(project, OlderFolder, Path.GetRelativePath(project, folder));
        return null;
    }
}
