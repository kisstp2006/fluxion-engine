// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Id;
using Fluxion.SceneText;

namespace Fluxion.ProjectTool;

/// <summary>Finds what a part of an instance is called where the instance stands: its UUID is made of the instance's and of what
/// the instance's own file calls it, level by level.</summary>
sealed class PartFinder(string project)
{
    private const char Separator = '/', NumberMark = '#';
    private const string SceneExtension = ".scene", JsonExtension = ".json";
    private const int UuidBytes = 16;

    /// <summary>The part at a path of names in the instance <paramref name="instance"/> of <paramref name="file"/>; null when the
    /// file has none there. A model's is taken as it is written, as only the engine's importer knows its nodes.</summary>
    public Guid? Find(string file, Guid instance, string path)
    {
        using var files = new GameFiles(project, project);
        return Find(files, file, Uuid.FromGuid(instance), path.Split(Separator))?.ToGuid();
    }

    private static Uuid? Find(GameFiles files, string file, Uuid instance, ReadOnlySpan<string> names)
    {
        if (!IsScene(files.Assets.PathOf(file) ?? file))
            return Uuid.FromName(instance, Encoding.UTF8.GetBytes(string.Join(Separator, names!)));
        var scene = SceneFile.Read(files.ReadBytes(file), file);
        var root = scene.Entities.FirstOrDefault(entity => entity.Parent is null);
        var entity = root;
        for (var at = 0; entity is not null; at++)
        {
            var called = entity == root ? instance : Within(instance, entity.Key);
            if (at == names.Length) return called;
            var (name, above) = (names[at], entity.Key);
            var child = Child(files, scene, above, name);
            if (child is null) return entity.Instance is { } inner ? Find(files, inner, called, names[at..]) : null;
            entity = child;
        }
        return null;
    }

    /// <summary>The child of that name; of several with one name the second is <c>Lamp#2</c>, and so on.</summary>
    private static SceneEntity? Child(GameFiles files, SceneFile scene, Guid above, string name)
    {
        SceneEntity? Numbered(string called, int number) =>
            scene.Entities.Where(each => each.Parent == above && NameOf(files, each) == called).ElementAtOrDefault(number - 1);
        if (Numbered(name, 1) is { } child) return child;
        var mark = name.LastIndexOf(NumberMark);
        return mark >= 0 && int.TryParse(name.AsSpan(mark + 1), out var number) && number > 0 ? Numbered(name[..mark], number) : null;
    }

    /// <summary>What an entity is called; an instance the scene gives no name is called as its own file's root.</summary>
    private static string NameOf(GameFiles files, SceneEntity entity)
    {
        if (entity.Name is { } name) return name;
        if (entity.Instance is not { } file) return "";
        var path = files.Assets.PathOf(file) ?? file;
        if (!IsScene(path)) return Path.GetFileNameWithoutExtension(path);
        return SceneFile.Read(files.ReadBytes(file), file).Entities.FirstOrDefault(static each => each.Parent is null) is { } root ? NameOf(files, root) : "";
    }

    private static bool IsScene(string path) => Path.GetExtension(path) is SceneExtension or JsonExtension;

    private static Uuid Within(Uuid instance, Guid part)
    {
        Span<byte> bytes = stackalloc byte[UuidBytes];
        Uuid.FromGuid(part).WriteBytes(bytes);
        return Uuid.FromName(instance, bytes);
    }
}
