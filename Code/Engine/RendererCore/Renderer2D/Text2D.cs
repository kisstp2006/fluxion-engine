// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Core.Graphics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

public enum TextAlignment : byte { Left, Center, Right }

/// <summary>Words on a <see cref="Transform2D"/>, the transform at the top left of the first line, or its middle or
/// right as <see cref="Alignment"/> says. What it says is the world's <see cref="Texts2D"/>, kept beside the entities:
/// <c>entity.SetText("Score")</c>.</summary>
[Component(Name = "Text2D", SnakeCaseFields = true)]
[GraphNode("Text in 2D", "Text", Icon = "documentWords", Words = "write label")]
public struct Text2D
{
    public FontId Font;
    /// <summary>Pixels to the em, before the transform's scale.</summary>
    public float Size = 16;
    public Color Color = Color.White;
    public TextAlignment Alignment;
    public float LineSpacing = 1;
    /// <summary>Lines break at the last space before this width; nought breaks them only where the words do.</summary>
    public float WrapWidth;
    [SavedAs("layer")] public short SortLayer;
    [SavedAs("order")] public float SortOrder;
    public bool Visible = true;
    /// <summary>The render layers it is on: a camera draws it where its cull mask has one of them.</summary>
    [LayersOf(Core.Project.LayerKind.Render2D)] public uint RenderLayers = 1;
    /// <summary>What draws its letters otherwise than plainly: a shader of the game's, which has each letter for itself, a tint, a blend.</summary>
    public Handle<Material2D> Material;

    public Text2D() { }
}

/// <summary>What each <see cref="Text2D"/> says, by its entity: a buffer each, written over in place, so a label that
/// changes every frame takes no memory.</summary>
public sealed class Texts2D : WorldModule
{
    private struct Held
    {
        public EntityId Id;
        public char[] Chars;
        public int Length;
        public uint Version;
    }

    private const int FirstRoom = 16;
    private Held[] _held = new Held[FirstRoom];

    protected override void Initialize() { }

    /// <summary>Says <paramref name="text"/>: nothing changes when it already did.</summary>
    public void Set(EntityId entity, ReadOnlySpan<char> text)
    {
        var index = (int)entity.Index;
        if (index >= _held.Length) Array.Resize(ref _held, Math.Max(index + 1, _held.Length * 2));
        ref var held = ref _held[index];
        if (held.Id == entity && held.Chars.AsSpan(0, held.Length).SequenceEqual(text)) return;
        if (held.Chars is null || held.Chars.Length < text.Length) held.Chars = new char[Math.Max(text.Length, FirstRoom)];
        text.CopyTo(held.Chars);
        held.Length = text.Length;
        held.Id = entity;
        held.Version++;
    }

    internal void Forget(EntityId entity)
    {
        if (entity.Index < (uint)_held.Length && _held[entity.Index].Id == entity) _held[entity.Index].Id = EntityId.None;
    }

    /// <summary>What it says, nothing for an entity that was never given words.</summary>
    public ReadOnlySpan<char> Of(EntityId entity)
    {
        var index = entity.Index;
        if (index >= (uint)_held.Length) return default;
        ref readonly var held = ref _held[index];
        return held.Id == entity ? held.Chars.AsSpan(0, held.Length) : default;
    }

    /// <summary>Changes each time what it says does.</summary>
    internal uint VersionOf(EntityId entity)
    {
        var index = entity.Index;
        return index < (uint)_held.Length && _held[index].Id == entity ? _held[index].Version : 0;
    }
}

/// <summary>What a <see cref="Text2D"/> or a 3D label says, in a scene: <c>text</c>, among its component's fields.</summary>
internal static class TextInScenes<T> where T : unmanaged
{
    private const string Key = "text";

    public static void Register() => SceneComponentMembers<T>.Register(Read, Write, Forget,
        new SceneField(Key, "Text", typeof(string), new FieldHints("What it says.", new MultilineAttribute())));

    private static bool Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json)
    {
        if (!json.ValueTextEquals(Key)) return false;
        json.Read();
        reader.World.ModuleOrAdd<Texts2D>().Set(entity, reader.Text(ref json, Key));
        return true;
    }

    private static void Forget(GameWorld world, EntityId entity)
    {
        if (world.TryGetModule<Texts2D>(out var texts)) texts.Forget(entity);
    }

    private static void Write(SceneWriter writer, EntityId entity)
    {
        var text = writer.World.TryGetModule<Texts2D>(out var texts) ? texts.Of(entity) : default;
        if (!text.IsEmpty || writer.WritesAll) writer.Json.WriteString(Key, text);
    }
}

#pragma warning disable CA2255 // A scene reads a text's words once this assembly is loaded, however it was reached.
file static class TextRegistration
{
    [ModuleInitializer]
    internal static void Register() => TextInScenes<Text2D>.Register();
}
#pragma warning restore CA2255

/// <summary>Words on entities.</summary>
public static class TextExtensions
{
    /// <summary>What its <see cref="Text2D"/> says.</summary>
    [ScriptApi, GraphNode("Show a text in the world", "Text", Icon = "documentWords", Words = "set text label write say score words 2d 3d")]
    public static void SetText(this Entity entity, ReadOnlySpan<char> text) => entity.World.ModuleOrAdd<Texts2D>().Set(entity.Id, text);

    public static ReadOnlySpan<char> Text(this Entity entity) => entity.World.ModuleOrAdd<Texts2D>().Of(entity.Id);
}

/// <summary>One glyph of laid-out text: its box from the label's origin, and its box in its font's sheet, in the sheet's
/// pixels: the sheet may grow, and the pixels stay where they were.</summary>
internal readonly record struct LaidGlyph(float X, float Y, float Width, float Height, float U0, float V0, float U1, float V1)
{
    public Vector2 From => new(X, Y);
    public Vector2 To => new(X + Width, Y + Height);
}

/// <summary>A label laid out into glyphs: lines broken, letters advanced and kerned, each line placed as its alignment
/// says, the first line's top at the origin.</summary>
internal sealed class LaidText
{
    private enum Kind : byte { Letter, Space, Newline }

    private struct Character
    {
        public Kind Kind;
        public Letter Letter;
        public float Advance, Kern;
    }

    private readonly List<Character> _characters = [];
    private readonly List<(int Start, int End, float Width)> _lines = [];
    public readonly List<LaidGlyph> Glyphs = [];
    /// <summary>The shelves of the font's sheet its glyphs stand on.</summary>
    public readonly List<ushort> Shelves = [];
    public int Hash;
    public float Width, Height;
    /// <summary>The box round the letters themselves, which may reach out of the lines' width and height: its left top and
    /// its right bottom.</summary>
    public Vector2 LettersFrom, LettersTo;
    public ulong UsedAt;

    /// <summary>The size a glyph is drawn into the sheet at, in whole pixels and at most the largest, and how much one
    /// of its pixels is stretched past that.</summary>
    public static (ushort Pixels, float Stretch) GlyphSize(float size)
    {
        var rounded = MathF.Round(size);
        if (rounded >= 1 && rounded <= FontFace.LargestGlyph) return ((ushort)rounded, 1);
        if (rounded > FontFace.LargestGlyph) return (FontFace.LargestGlyph, MathF.Min(size, 65536) / FontFace.LargestGlyph);
        return (1, 1);
    }

    /// <summary>Lays it out again if that is not how it is laid out.</summary>
    public void Fit(FontFace face, in Text2D label, ReadOnlySpan<char> text, uint version)
    {
        var hash = HashOf(face, label, version);
        if (Hash != hash || Glyphs.Count == 0)
        {
            Make(face, label, text);
            Hash = hash;
        }
        // Glyphs moved while it was laid out itself: some of those it began with are elsewhere by now.
        if (HashOf(face, label, version) != hash) Hash = 0;
    }

    public void Make(FontFace face, in Text2D label, ReadOnlySpan<char> text)
    {
        _characters.Clear();
        _lines.Clear();
        Glyphs.Clear();
        Shelves.Clear();
        (LettersFrom, LettersTo) = (new Vector2(float.PositiveInfinity), new Vector2(float.NegativeInfinity));
        var (pixels, stretch) = GlyphSize(label.Size);
        var (ascent, lineHeight) = face.LineAt(pixels);
        Measure(face, text, pixels, stretch);
        BreakLines(label.WrapWidth);
        ascent *= stretch;
        lineHeight *= stretch;
        var top = 0f;
        var widest = 0f;
        foreach (var (start, end, width) in _lines)
        {
            var baseline = top + ascent;
            var pen = Shift(label.Alignment, width);
            for (var at = start; at < end; at++)
            {
                var character = _characters[at];
                if (at > start) pen += character.Kern;
                if (character.Kind == Kind.Letter)
                {
                    var entry = face.Glyph(character.Letter, pixels);
                    if (entry.Width > 0)
                    {
                        var glyph = new LaidGlyph(pen + entry.Left * stretch, baseline - entry.Top * stretch, entry.Width * stretch, entry.Height * stretch,
                            entry.X, entry.Y, entry.X + entry.Width, entry.Y + entry.Height);
                        Glyphs.Add(glyph);
                        if (!Shelves.Contains(entry.Shelf)) Shelves.Add(entry.Shelf);
                        LettersFrom = Vector2.Min(LettersFrom, glyph.From);
                        LettersTo = Vector2.Max(LettersTo, glyph.To);
                    }
                }
                pen += character.Advance;
            }
            top += lineHeight * label.LineSpacing;
            widest = MathF.Max(widest, width);
        }
        Width = widest;
        Height = top;
    }

    private void Measure(FontFace face, ReadOnlySpan<char> text, ushort pixels, float stretch)
    {
        var previous = default(Letter);
        var (file, units) = (face.Face, face.ScaleOf(0, pixels) * stretch);
        var afterCharacter = false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value == '\n')
            {
                _characters.Add(new Character { Kind = Kind.Newline });
                afterCharacter = false;
                continue;
            }
            var letter = face.LetterFor(rune.Value);
            if (letter.Font != previous.Font) (file, units) = (face.FileOf(letter.Font), face.ScaleOf(letter.Font, pixels) * stretch);
            var character = new Character
            {
                Kind = rune.Value is ' ' or '\t' ? Kind.Space : Kind.Letter,
                Letter = letter,
                Advance = file.Advance(letter.Glyph) * units,
            };
            if (afterCharacter && previous.Font == letter.Font) character.Kern = file.Kern(previous.Glyph, letter.Glyph) * units;
            _characters.Add(character);
            previous = letter;
            afterCharacter = true;
        }
    }

    private void BreakLines(float wrapWidth)
    {
        var wrap = wrapWidth > 0 && float.IsFinite(wrapWidth) ? wrapWidth : float.PositiveInfinity;
        var start = 0;
        var pen = 0f;
        var lastSpace = -1;
        for (var at = 0; at < _characters.Count; at++)
        {
            var character = _characters[at];
            if (character.Kind == Kind.Newline)
            {
                _lines.Add((start, at, WidthOf(start, at)));
                start = at + 1;
                pen = 0;
                lastSpace = -1;
                continue;
            }
            pen += character.Advance + (at > start ? character.Kern : 0);
            if (character.Kind == Kind.Space) lastSpace = at;
            else if (pen > wrap && lastSpace > start)
            {
                _lines.Add((start, lastSpace, WidthOf(start, lastSpace)));
                start = lastSpace + 1;
                lastSpace = -1;
                pen = 0;
                for (var again = start; again <= at; again++) pen += _characters[again].Advance + (again > start ? _characters[again].Kern : 0);
            }
        }
        _lines.Add((start, _characters.Count, WidthOf(start, _characters.Count)));
    }

    /// <summary>How wide the characters from <paramref name="start"/> are, spaces at the end left out.</summary>
    private float WidthOf(int start, int end)
    {
        while (end > start && _characters[end - 1].Kind == Kind.Space) end--;
        var width = 0f;
        for (var at = start; at < end; at++) width += _characters[at].Advance + (at > start ? _characters[at].Kern : 0);
        return width;
    }

    private static float Shift(TextAlignment alignment, float width) => alignment switch
    {
        TextAlignment.Center => -width / 2,
        TextAlignment.Right => -width,
        _ => 0,
    };

    /// <summary>What decides the layout: a change to any lays it out again.</summary>
    private static int HashOf(FontFace face, in Text2D label, uint version) =>
        HashCode.Combine(face, face.Version, label.Size, label.Alignment, label.WrapWidth, label.LineSpacing, version);
}
