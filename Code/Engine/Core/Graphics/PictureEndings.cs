// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Graphics;

/// <summary>The endings of the picture files the engine reads.</summary>
public static class PictureEndings
{
    public static IReadOnlyList<string> All { get; } = [".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi"];
}
