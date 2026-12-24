// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;

namespace Fluxion.Assets;

/// <summary>By what a file is known to be the one that was read.</summary>
/// <param name="Time">Of its last change, in ticks; zero for no file.</param>
/// <param name="IsUnsure">It could not be read, or was so soon after its change that another could have followed at the same
/// time: it is read again the next time.</param>
internal readonly record struct FileMark(long Size, long Time, bool IsUnsure = false)
{
    public bool IsThere => Time != 0;
    public DateTime Changed => new(Time, DateTimeKind.Utc);
    public bool IsSame(FileMark other) => Size == other.Size && Time == other.Time;
}

/// <summary>A file of the project with what lies beside it, or what is left beside one that is gone.</summary>
internal sealed record IndexEntry(string Path)
{
    public FileMark File { get; init; }
    public FileMark Uid { get; init; }
    public FileMark Import { get; init; }
    /// <summary>What the <c>.uid</c> file says, whether or not the asset is there.</summary>
    public AssetId Id { get; init; }
    /// <summary>What was read in the file; for one that is gone, what it was.</summary>
    public UInt128 Content { get; init; }
    /// <summary>As <see cref="ReadFile.Sample"/>; what it was, for one that is gone.</summary>
    public UInt128 Sample { get; init; }
    public bool IsData { get; init; }
    public AssetName[] Names { get; init; } = [];
    public AssetName[] ImportNames { get; init; } = [];
    /// <summary>The file as it was last there.</summary>
    public FileMark Last { get; init; }
    /// <summary>In which comparison the file came or went.</summary>
    public int Since { get; init; }

    /// <summary>The id by which others find it.</summary>
    public AssetId AssetId => File.IsThere ? Id : AssetId.None;
    /// <summary>All that it names, itself or by its import settings.</summary>
    public IEnumerable<AssetName> AllNames => ImportNames.Length == 0 ? Names : Names.Union(ImportNames);
}

/// <summary>A file as it is found on the disk, before it is read.</summary>
internal struct FoundFile
{
    /// <summary>As the file itself is spelled, which what lies beside it need not be.</summary>
    public string? Path;
    public FileMark File, Uid, Import;
}
