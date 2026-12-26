// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Assets;

/// <summary>How a picture is brought in, in 2D and in 3D: see <see cref="ImportFile"/>. What a scene or a material says of a
/// picture itself goes before it.</summary>
[ImportSettings("picture")]
public sealed class PictureImport
{
    /// <summary>How it is read between its texels: nearest keeps pixel art's pixels square.</summary>
    public PictureFilter Filter;
    /// <summary>What it shows past its edge.</summary>
    public PictureWrap Wrap;
    /// <summary>Whether a surface in 3D keeps it compressed, in a quarter of the memory. In 2D none is.</summary>
    public PictureCompression Compression;
    /// <summary>The longest side a surface in 3D keeps it at, halved until it fits: nought for the project's. In 2D it keeps its
    /// size, as sprites are cut from it by its texels.</summary>
    [Unit("px"), Range(0, 16384)] public int MaxSize;
}

/// <summary>How a picture is read between its texels.</summary>
public enum PictureFilter : byte
{
    /// <summary>As the project says for 2D, and smoothly in 3D.</summary>
    Project,
    /// <summary>Smoothly.</summary>
    Linear,
    /// <summary>Square texels.</summary>
    Nearest,
}

/// <summary>What a picture shows past its edge.</summary>
public enum PictureWrap : byte
{
    /// <summary>Its edge in 2D, and itself again in 3D.</summary>
    Usual,
    /// <summary>Its edge.</summary>
    Clamp,
    /// <summary>Itself again.</summary>
    Repeat,
    /// <summary>Itself mirrored, in 2D; in 3D itself again.</summary>
    Mirror,
    /// <summary>In 3D its edge to the left and the right, and itself again above and below. In 2D itself again.</summary>
    ClampU,
    /// <summary>In 3D its edge above and below, and itself again to the left and the right. In 2D itself again.</summary>
    ClampV,
}

public enum PictureCompression : byte
{
    /// <summary>As the project says.</summary>
    Project,
    Compressed,
    Uncompressed,
}
