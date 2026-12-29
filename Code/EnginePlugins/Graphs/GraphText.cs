// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;

namespace Fluxion.Plugins.Scripting;

/// <summary>What is to be known of a graph's file besides what the graph is: whether it is its text or what that was compiled to, and where in the text something
/// stands.</summary>
internal static class GraphText
{
    /// <summary>What a game writes the API of its graphs into for the tools that ask it.</summary>
    public const string ApiFile = "graphs.api.json";
    private const byte LineEnd = (byte)'\n';
    private const string EntryKind = "entry";

    /// <summary>Whether it holds what the VM loads rather than the graph's text: the first four bytes say.</summary>
    public static bool IsCompiled(ReadOnlySpan<byte> file) => file.StartsWith("FXGB"u8);

    public static string Of(ReadOnlySpan<byte> file) => Encoding.UTF8.GetString(WithoutMark(file));

    /// <summary>Whether reading a text throws this because it is no graph's.</summary>
    public static bool IsUnreadable(Exception thrown) => thrown is JsonException or FormatException or InvalidOperationException or KeyNotFoundException;

    private static ReadOnlySpan<byte> WithoutMark(ReadOnlySpan<byte> file) => file.StartsWith(Encoding.UTF8.Preamble) ? file[Encoding.UTF8.Preamble.Length..] : file;

    /// <summary>The line on which a node of a graph begins, or its function where the node is nought, counted from 1; nought where there is none, as in
    /// what a text was compiled to.</summary>
    /// <param name="function">What the function is called; empty where it is not known. Functions may have nodes of the same number, and it is then the first
    /// that is more than where a function begins.</param>
    public static int LineOf(ReadOnlySpan<byte> file, string function, uint node)
    {
        if (IsCompiled(file)) return 0;
        var text = WithoutMark(file);
        try
        {
            return PlaceOf(text, function, node) is >= 0 and var at ? text[..(int)at].Count(LineEnd) + 1 : 0;
        }
        catch (JsonException)
        {
            // A file broken off in the middle has no nodes to stand anywhere.
            return 0;
        }
    }

    private static long PlaceOf(ReadOnlySpan<byte> text, string function, uint node)
    {
        var json = new Utf8JsonReader(text, HandWrittenJson.Reader);
        long found = -1;
        if (!json.Read() || !Enter(ref json, "functions"u8)) return found;
        while (json.Read() && json.TokenType == JsonTokenType.StartObject)
        {
            var (its, name) = (json.TokenStartIndex, NameOf(json));
            if (function.Length > 0 && name != function)
            {
                json.Skip();
                continue;
            }
            if (node == 0) return function.Length > 0 ? its : found;
            var depth = json.CurrentDepth;
            if (!Enter(ref json, "nodes"u8)) continue;
            while (json.Read() && json.TokenType == JsonTokenType.StartObject)
            {
                var (at, (number, kind)) = (json.TokenStartIndex, NodeAt(json));
                json.Skip();
                if (number != node) continue;
                if (kind != EntryKind) return at;
                if (found < 0) found = at;
            }
            while (json.CurrentDepth > depth && json.Read()) { }
        }
        return found;
    }

    /// <summary>From an object's beginning into the list that its member holds; where there is none, to the object's end.</summary>
    private static bool Enter(ref Utf8JsonReader json, ReadOnlySpan<byte> member)
    {
        if (json.TokenType != JsonTokenType.StartObject) return false;
        while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
        {
            var isIt = json.ValueTextEquals(member);
            json.Read();
            if (isIt && json.TokenType == JsonTokenType.StartArray) return true;
            json.Skip();
        }
        return false;
    }

    // Each reads on with a copy, so that the reader it is given stays where it is.
    private static string? NameOf(Utf8JsonReader json)
    {
        while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
        {
            var isIt = json.ValueTextEquals("name"u8);
            json.Read();
            if (isIt) return json.TokenType == JsonTokenType.String ? json.GetString() : null;
            json.Skip();
        }
        return null;
    }

    private static (uint Number, string? Kind) NodeAt(Utf8JsonReader json)
    {
        var (number, kind) = (0u, (string?)null);
        while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
        {
            var (isId, isKind) = (json.ValueTextEquals("id"u8), json.ValueTextEquals("kind"u8));
            json.Read();
            if (isId && json.TokenType == JsonTokenType.Number) json.TryGetUInt32(out number);
            else if (isKind && json.TokenType == JsonTokenType.String) kind = json.GetString();
            else json.Skip();
        }
        return (number, kind);
    }
}
