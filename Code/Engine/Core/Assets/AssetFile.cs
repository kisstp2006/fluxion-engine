// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Assets;

/// <summary>Reads files that an <see cref="AssetFieldsAttribute"/> class describes: over what a new one has come the keys of the file's
/// bases, the furthest first, then its own. A value that a key cannot have costs that key alone. Any thread reads.
/// <code>
/// var storm = AssetFile.Read&lt;Weather&gt;(files, "res://weather/storm.weather");
/// </code></summary>
public static class AssetFile
{
    /// <param name="reader">Finds the assets that the file names, and is told what cannot be read; none for the log.</param>
    public static T Read<T>(GameFiles files, string path, AssetFieldsReader? reader = null) where T : class
    {
        var fields = DescriptorOf(typeof(T));
        ArgumentNullException.ThrowIfNull(files);
        var read = fields.Create();
        using var chain = Open(files, path, files.ReadBytes(PathAs(files, path, fields)), fields);
        ReadInto(read, chain, fields, reader ?? new AssetFieldsReader());
        return (T)read;
    }

    /// <summary>The file with those it goes on from, for who has more to do with them than <see cref="Read"/>. Throws where the file itself is
    /// no JSON.</summary>
    /// <param name="quiet">Says nothing in the log and throws nothing, for who only asks which files there are.</param>
    public static JsonWithBases Open(GameFiles files, string path, byte[] bytes, AssetFieldsDescriptor fields, bool quiet = false)
    {
        ArgumentNullException.ThrowIfNull(files);
        return JsonWithBases.Read(files, files.Assets.PathOf(path) ?? path, bytes, new(one => InnerFiles.PathAs(one, fields.Endings), static _ => null, IsNeeded: !quiet), quiet);
    }

    /// <summary>Where the files have the bytes of the one at <paramref name="path"/>, which may be of another kind that is read as this
    /// (<see cref="InnerFiles"/>).</summary>
    public static string PathAs(GameFiles files, string path, AssetFieldsDescriptor fields)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(fields);
        var file = files.Assets.PathOf(path) ?? path;
        return InnerFiles.PathAs(file, fields.Endings) ?? file;
    }

    /// <summary>What the files say, into <paramref name="target"/>, which keeps what none of them says.</summary>
    public static void ReadInto(object target, JsonWithBases files, AssetFieldsDescriptor fields, AssetFieldsReader reader)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(reader);
        reader.Fields = fields;
        for (var at = files.Files.Count - 1; at >= 0; at--)
        {
            reader.File = files.Files[at].Path;
            fields.Read(target, files.Files[at].Json.RootElement, reader);
        }
    }

    /// <summary>The files that a described one is made of, itself first: those to look at again when one of them changes.</summary>
    public static IReadOnlyList<string> FilesOf(GameFiles files, string path)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (AssetFieldsCatalog.For(path) is not { } fields || !files.TryReadBytes(path, out var bytes)) return [path];
        using var chain = Open(files, path, bytes, fields, quiet: true);
        var paths = chain.Files.Select(file => AssetDatabase.FileOf(file.Path)).DefaultIfEmpty(path);
        return [.. chain.Further is { } further ? paths.Append(further) : paths];
    }

    private static AssetFieldsDescriptor DescriptorOf(Type type) =>
        AssetFieldsCatalog.Find(type) ?? throw new ArgumentException($"{type.Name} is read from no file: it has no [AssetFields]");
}
