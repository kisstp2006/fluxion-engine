// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Id;

namespace Fluxion.Core.Assets;

/// <summary>An asset, by the UUID kept beside its file (<c>art/hero.png.uid</c>, one line, <c>uid://…</c>): the
/// same after the file is renamed or moved with it. Everything saved names an asset this way, never by path.</summary>
public readonly record struct AssetId(Uuid Uuid)
{
    public const string Scheme = "uid://";

    /// <summary>No asset: what a field that names none holds.</summary>
    public static AssetId None => default;

    public bool IsNone => Uuid == default;

    /// <summary><c>uid://</c> and the UUID: how a <c>.uid</c> file and a saved reference spell it.</summary>
    public override string ToString() => Scheme + Uuid;

    /// <summary>A <c>uid://…</c> text, or a bare UUID; false for anything else.</summary>
    public static bool TryParse(ReadOnlySpan<char> text, out AssetId id)
    {
        text = text.Trim();
        if (text.StartsWith(Scheme, StringComparison.Ordinal)) text = text[Scheme.Length..];
        var parsed = Uuid.TryParse(text.ToString(), out var uuid);
        id = parsed ? new AssetId(uuid) : default;
        return parsed;
    }

    /// <summary>The UUID a generated <c>GameAssets</c> constant was written from.</summary>
    public static AssetId Parse(string text) =>
        TryParse(text, out var id) ? id : throw new FormatException($"'{text}' is not an asset's uid:// or UUID");
}
