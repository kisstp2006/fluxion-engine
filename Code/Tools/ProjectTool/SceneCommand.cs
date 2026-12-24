// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.SceneText;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion scene</c>: looks into a scene file and changes one value in it, leaving every other byte as it is.</summary>
static class SceneCommand
{
    private const string ListUsage = "fluxion scene list <file>";
    private const string SetUsage = "fluxion scene set <file> <entity> <part/field> <json>";
    private const string ChangesUsage = "fluxion scene changes <file>";
    private const string ChangeUsage = "fluxion scene change <file> <instance> <part of it> <component/field> <json>";
    private const string BackUsage = "fluxion scene back <file> <instance> <part of it> [<component/field>]";
    /// <summary>Where a project keeps the versions of a scene before it was saved.</summary>
    private const string OlderFolder = ".fluxion/older";

    private const string NextLine = "\n       ";
    public const string Usage = ListUsage + NextLine + SetUsage + NextLine + ChangesUsage + NextLine + ChangeUsage + NextLine + BackUsage;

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
                    Console.WriteLine("What an instance of another scene or a model holds is changed by \"change\" and put back by \"back\"; the part is its UUID or a path of names in the instance, such as Arm/Lamp.");
                    return 0;
                case ["list", var path]:
                    return List(SceneFile.Open(path));
                case ["set", var path, var entity, var place, var json]:
                    return Set(SceneFile.Open(path), entity, place, json);
                case ["changes", var path]:
                    return Changes(SceneFile.Open(path));
                case ["change", var path, var instance, var part, var place, var json]:
                    return Inside(SceneFile.Open(path), instance, part, place, (edit, key, uuid, partPath) => edit.SetInside(key, uuid, partPath, place, json));
                case ["back", var path, var instance, var part, var place]:
                    return Inside(SceneFile.Open(path), instance, part, place, (edit, key, uuid, _) => edit.PutBack(key, uuid, place));
                case ["back", var path, var instance, var part]:
                    return Inside(SceneFile.Open(path), instance, part, "", static (edit, key, uuid, _) => edit.PutBack(key, uuid));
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

    private static int Changes(SceneFile file)
    {
        foreach (var entity in file.Entities)
            foreach (var change in entity.Changes)
                Console.WriteLine($"{change.Part}  {file.PathOf(entity)} > {change.Path}  {(change.IsDeleted ? "deleted" : string.Join(' ', change.Changed))}");
        return 0;
    }

    /// <summary>The entity of that UUID, name or path; null, with what is wrong said, when there is none or more than one.</summary>
    private static SceneEntity? Named(SceneFile file, string name)
    {
        var named = Guid.TryParse(name, out var key) && file.Find(key) is { } known ? [known] : file.Named(name);
        if (named.Count != 1)
        {
            Console.Error.WriteLine(named.Count == 0 ? $"{file.Name} has no entity {name}" : $"{file.Name} has {named.Count} entities {name}, and nothing is changed. Name one by its UUID or its path:");
            foreach (var each in named) Console.Error.WriteLine($"{each.Key}  {file.PathOf(each)}");
            return null;
        }
        return named[0];
    }

    private static int Inside(SceneFile file, string instance, string part, string place, Action<SceneEdit, Guid, Guid, string> change)
    {
        if (Named(file, instance) is not { } entity) return 1;
        if (entity.Instance is not { } source)
        {
            Console.Error.WriteLine($"{file.PathOf(entity)} is no instance: change it with \"set\"");
            return 1;
        }
        var partPath = part;
        if (Guid.TryParse(part, out var uuid)) partPath = entity.Changes.FirstOrDefault(known => known.Part == uuid)?.Path ?? "";
        else if (entity.Changes.FirstOrDefault(known => known.Path == part)?.Part is { } known) uuid = known;
        else if (ProjectOf(file.Name) is { } project && new PartFinder(project).Find(source, entity.Key, part) is { } found) uuid = found;
        else
        {
            Console.Error.WriteLine($"{source} has no part {part}, and nothing is changed");
            return 1;
        }
        using var edit = file.Edit($"change {partPath} {place}");
        change(edit, entity.Key, uuid, partPath);
        if (edit.Commit() is null) Console.WriteLine($"{file.PathOf(entity)} > {partPath} is so already");
        else
        {
            SceneSaver.Save(file, file.Name, OlderVersionsOf(file.Name));
            var now = entity.Changes.ToList().FindIndex(changed => changed.Part == uuid);
            Console.WriteLine($"{file.PathOf(entity)} > {partPath}: {(now < 0 ? "as its own file has it" : entity.Json($"changes/{now}"))}");
        }
        return 0;
    }

    private static int Set(SceneFile file, string name, string place, string json)
    {
        if (Named(file, name) is not { } entity) return 1;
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
    private static string? OlderVersionsOf(string path) =>
        ProjectOf(path) is { } project ? Path.Combine(project, OlderFolder, Path.GetRelativePath(project, FolderOf(path))) : null;

    private static string FolderOf(string path) => Path.GetDirectoryName(Path.GetFullPath(path))!;

    /// <summary>The folder of the project a file is in, or null when it is in none.</summary>
    private static string? ProjectOf(string path)
    {
        for (var project = FolderOf(path); project is not null; project = Path.GetDirectoryName(project))
            if (File.Exists(Path.Combine(project, ProjectFile.FileName))) return project;
        return null;
    }
}
