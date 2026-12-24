// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Core.Credits;

/// <summary>A part of the engine someone else made, or the engine itself.</summary>
/// <param name="Name">What it is called.</param>
/// <param name="Use">What the engine has it for, in a sentence.</param>
/// <param name="Author">Whose work it is.</param>
/// <param name="Licence">The licence's name.</param>
/// <param name="Link">Where it is from.</param>
/// <param name="IsPublicDomain">Whether its author gave it to everyone and asks for no credit.</param>
/// <param name="Text">The licence with its copyright notice, which goes wherever the part goes.</param>
public sealed record Credit(string Name, string Use, string Author, string Licence, string Link, bool IsPublicDomain, string Text)
{
    /// <summary>The files and folders it is the credit for: the engine's, a library's (<c>../</c>), or by name alone a
    /// library's that lies beside the program.</summary>
    internal IReadOnlyList<string> Covers { get; init; } = [];
}

/// <summary>Whose work the engine is made with: what the tool interface's About window shows, for a game's own credits
/// too. A game that is given to others carries these parts, and most of their licences ask that it says so.</summary>
public static class EngineCredits
{
    private const string Folder = "Fluxion.Core.Credits.", List = Folder + "Credits.json";

    static EngineCredits()
    {
        using var document = JsonDocument.Parse(EmbeddedFile.Read(List), new() { CommentHandling = JsonCommentHandling.Skip });
        Engine = Read(document.RootElement.GetProperty("engine"));
        All = [.. document.RootElement.GetProperty("credits").EnumerateArray().Select(Read)];
    }

    /// <summary>The engine itself.</summary>
    public static Credit Engine { get; }

    /// <summary>The parts others made: those whose licence asks for a credit first.</summary>
    public static IReadOnlyList<Credit> All { get; }

    private static Credit Read(JsonElement said)
    {
        string Word(string name) => said.GetProperty(name).GetString()!;
        return new(Word("name"), Word("use"), Word("author"), Word("licence"), Word("link"), said.TryGetProperty("publicDomain", out var free) && free.GetBoolean(),
            EmbeddedFile.ReadText(Folder + Word("text")))
        {
            Covers = said.TryGetProperty("covers", out var covers) ? [.. covers.EnumerateArray().Select(cover => cover.GetString()!)] : [],
        };
    }
}
