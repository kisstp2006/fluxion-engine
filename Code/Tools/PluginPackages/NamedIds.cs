// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.RegularExpressions;
using Fluxion.Core.Assets;

namespace Fluxion.PluginPackages;

/// <summary>The assets that a file names, and how it is made to name others: a scene, a material or a graph says <c>uid://</c> and a UUID, wherever that stands in its text.</summary>
internal static partial class NamedIds
{
    /// <summary>A file with a 0 near its start is no text.</summary>
    private const int LookedAt = 8192;

    [GeneratedRegex("(?<![0-9a-fA-F])[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}(?![0-9a-fA-F])")]
    private static partial Regex Uuids { get; }

    private static bool IsText(byte[] bytes) => !bytes.AsSpan(0, Math.Min(bytes.Length, LookedAt)).Contains((byte)0);

    /// <summary>The ids in a file, of whatever they are.</summary>
    public static IEnumerable<AssetId> In(byte[] bytes) =>
        // One sign for each byte, so that places in the text are places in the file.
        IsText(bytes) ? Uuids.Matches(Encoding.Latin1.GetString(bytes)).Select(found => AssetId.TryParse(found.Value, out var id) ? id : default).Distinct() : [];

    /// <summary>The same file where it names the assets in <paramref name="now"/> by their new ids.</summary>
    public static byte[] With(byte[] bytes, IReadOnlyDictionary<AssetId, AssetId> now)
    {
        if (now.Count == 0 || !IsText(bytes)) return bytes;
        var changed = (byte[])bytes.Clone();
        foreach (Match found in Uuids.Matches(Encoding.Latin1.GetString(bytes)))
            if (AssetId.TryParse(found.Value, out var id) && now.TryGetValue(id, out var other)) Encoding.ASCII.GetBytes(other.Uuid.ToString()).CopyTo(changed, found.Index);
        return changed;
    }
}
