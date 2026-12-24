// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;

namespace Fluxion.Core.Graphics;

/// <summary>The engine's icons: each a character of one font, which both the tool interface and a game's own draw text
/// with, so an icon goes wherever a word does, in its colour and size: <c>$"{Icons.Settings} Settings"</c>.</summary>
public static partial class Icons
{
    /// <summary>The characters the icons are among: private ones, which no other font has.</summary>
    public const char First = '\uF000', Last = '\uF5FF';
    /// <summary>The font's file: a TrueType font.</summary>
    public static byte[] Font { get; } = EmbeddedFile.Read("Fluxion.Core.Icons.ttf");
}
