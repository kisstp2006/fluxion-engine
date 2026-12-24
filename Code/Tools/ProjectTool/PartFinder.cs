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
    private const char Separator = '/';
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
        if (Path.GetExtension(files.Assets.PathOf(file) ?? file) is not (SceneExtension or JsonExtension))
            return Uuid.FromName(instance, Encoding.UTF8.GetBytes(string.Join(Separator, names!)));
        var scene = SceneFile.Read(files.ReadBytes(file), file);
        var root = scene.Entities.FirstOrDefault(entity => entity.Parent is null);
        var entity = root;
        for (var at = 0; entity is not null; at++)
        {
            var called = entity == root ? instance : Within(instance, entity.Key);
            if (at == names.Length) return called;
            var (name, above) = (names[at], entity.Key);
            var child = scene.Entities.FirstOrDefault(each => each.Parent == above && each.Name == name);
            if (child is null) return entity.Instance is { } inner ? Find(files, inner, called, names[at..]) : null;
            entity = child;
        }
        return null;
    }

    private static Uuid Within(Uuid instance, Guid part)
    {
        Span<byte> bytes = stackalloc byte[UuidBytes];
        Uuid.FromGuid(part).WriteBytes(bytes);
        return Uuid.FromName(instance, bytes);
    }
}
