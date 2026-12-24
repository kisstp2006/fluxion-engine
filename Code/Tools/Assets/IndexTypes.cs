// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.Assets;

/// <summary>A file of the project.</summary>
/// <param name="Path">From the project's folder, <c>art/hero.png</c>.</param>
/// <param name="Id">None for one that has no <c>.uid</c> file, as code.</param>
/// <param name="Content">A number made from all its bytes; zero for a file that is no text, of which only pieces are read.</param>
public sealed record IndexedFile(string Path, AssetId Id, long Size, DateTime Changed, UInt128 Content);

/// <summary>A file that names an asset. What a <c>.import</c> file names, the asset beside it uses.</summary>
public sealed record AssetUser(string Path, UseKind Kind);

/// <summary>Where a file names an asset.</summary>
/// <param name="File">The file itself, or the <c>.import</c> file beside it.</param>
/// <param name="Line">From 1, as is the column.</param>
/// <param name="Text">The line, without the space around it; a long one is cut.</param>
/// <param name="Entity">The entity it stands in, in a scene, and its name where it has one.</param>
public sealed record UsePlace(string File, int Line, int Column, string Text, UseKind Kind, Guid? Entity, string? EntityName);

/// <summary>What became of the project between two comparisons.</summary>
/// <param name="Changed">Assets whose own file or import settings are others now.</param>
/// <param name="Moved">With the path each had before.</param>
/// <param name="Paths">Every file that came, went or changed, with those that are no assets.</param>
/// <param name="NotRead">Files another program holds: they are tried again with the next comparison, so one should follow soon.</param>
public sealed record IndexChanges(IReadOnlyCollection<AssetId> Added, IReadOnlyCollection<AssetId> Changed, IReadOnlyCollection<(AssetId Id, string From)> Moved,
    IReadOnlyCollection<AssetId> Gone, IReadOnlyCollection<string> Paths, IReadOnlyCollection<string> NotRead)
{
    public bool IsEmpty => Paths.Count == 0;
}

public enum IndexProblemKind
{
    /// <summary>Two files have one id, so what names it may mean either.</summary>
    DoubledId,
    /// <summary>A <c>.uid</c> file whose asset is not there.</summary>
    LostId,
    /// <summary>A file of data names an asset that is not there.</summary>
    MissingAsset,
}

/// <summary>Something wrong with the project's assets.</summary>
/// <param name="Path">The file that should get another id; the one that is gone; or the one that names what is missing.</param>
/// <param name="Id">The doubled, lost or missing id; none where a path is missing.</param>
/// <param name="Other">The file that keeps the id, or where the lost file is now, if that is known.</param>
/// <param name="Name">What is missing, <c>uid://…</c> or <c>res://…</c>.</param>
/// <param name="IsSure">It is known what puts it right, <see cref="AssetIndex.PutRight"/> does it, and nobody need be asked.</param>
public sealed record IndexProblem(IndexProblemKind Kind, string Path, AssetId Id, string? Other = null, string? Name = null, bool IsSure = false);
