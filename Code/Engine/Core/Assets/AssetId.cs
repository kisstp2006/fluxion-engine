// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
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

    /// <summary>A part of this asset that an importer made - a model's <c>mesh/0</c> or <c>animations</c> - by a
    /// name-based UUID (RFC 9562, version 5) of this one's and the part's name: the same every time it is imported,
    /// on any machine, so what was saved naming it still does.</summary>
    public AssetId Part(string part)
    {
        ArgumentException.ThrowIfNullOrEmpty(part);
        const int UuidBytes = 16;
        const int VersionByte = 6;
        const int VariantByte = 8;
        const byte NameBasedSha1 = 0x50;
        const byte Rfc4122Variant = 0x80;
        var name = Encoding.UTF8.GetBytes(part);
        var hashed = new byte[UuidBytes + name.Length];
        Uuid.WriteBytes(hashed);
        name.CopyTo(hashed, UuidBytes);
        Span<byte> digest = stackalloc byte[SHA1.HashSizeInBytes];
        SHA1.HashData(hashed, digest);
        digest[VersionByte] = (byte)((digest[VersionByte] & 0x0F) | NameBasedSha1);
        digest[VariantByte] = (byte)((digest[VariantByte] & 0x3F) | Rfc4122Variant);
        return new AssetId(new Uuid(digest[..UuidBytes]));
    }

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
