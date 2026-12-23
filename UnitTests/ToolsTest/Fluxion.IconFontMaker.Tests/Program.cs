// SPDX-License-Identifier: MIT OR Apache-2.0
// The icon font's maker: what lines, round ends and corners, circles, holes, arcs and mirrored parts of a drawing ink,
// read back from the font by both readers the engine has, and that the engine's own font is what its drawings make.
using System.Reflection;
using Fluxion.Gui;
using Fluxion.IconFontMaker;
using Font = Fluxion.RendererCore.Fonts.Font;

const char Mark = '\uF000';
const int Side = 21, Scale = 8;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

// Eight pixels for each of the drawing's units, so that a place in it is a place in the picture.
byte[] Draw(string content, string attributes = "fill=\"none\" stroke=\"currentColor\" stroke-linecap=\"round\" stroke-linejoin=\"round\"", float margin = 0, float pen = 1)
{
    var outlines = SvgDrawing.Read($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Side}\" height=\"{Side}\"><g {attributes}>{content}</g></svg>", out var side, margin, pen);
    return Rasterize(TrueTypeWriter.Write([(outlines, side)], Mark), Mark);
}

byte[] Rasterize(byte[] font, char mark)
{
    var picture = new byte[Side * Scale * Side * Scale];
    if (!TrueTypeFont.TryLoad(font, out var read)) return picture;
    var source = new GuiTrueTypeFontSource(read, "icons");
    if (!source.TryGetGlyph(mark, Side * Scale, out var glyph) || glyph.Width == 0) return picture;
    var coverage = new byte[glyph.Width * glyph.Height];
    source.RasterizeGlyph(mark, Side * Scale, coverage, glyph.Width);
    var (left, top) = ((int)MathF.Round(glyph.OffsetX), (int)MathF.Round(glyph.OffsetY));
    for (var row = 0; row < glyph.Height; row++)
        for (var column = 0; column < glyph.Width; column++)
            if (row + top is >= 0 and < Side * Scale && column + left is >= 0 and < Side * Scale)
                picture[(row + top) * Side * Scale + column + left] = coverage[row * glyph.Width + column];
    return picture;
}

bool Inked(byte[] picture, float x, float y) => picture[(int)(y * Scale) * Side * Scale + (int)(x * Scale)] > 127;
// A full pixel is read as 254 or 255.
float Area(byte[] picture) => picture.Sum(value => MathF.Min(value, 254) / 254) / (Scale * Scale);
bool Near(float value, float wanted, float tolerance = 0.05f) => MathF.Abs(value - wanted) < tolerance;

var line = Draw("<path d=\"m5 10h10\"/>");
Check(Inked(line, 10, 10.3f) && Inked(line, 4.7f, 10) && !Inked(line, 4.3f, 10) && !Inked(line, 10, 10.7f), "a line is as thick as its pen, with round ends");
Check(Near(Area(line), 10 + MathF.PI / 4), $"and inks {Area(line)}, not {10 + MathF.PI / 4}");

var corner = Draw("<path d=\"M5 5 L15 5 L15 15\"/>");
Check(Inked(corner, 15.3f, 4.8f) && !Inked(corner, 15.45f, 4.55f) && Inked(corner, 14.7f, 5.3f), "a corner is round outside and full inside");
var closed = Draw("<path d=\"m5 5h10v10h-10z\"/>");
Check(Near(Area(closed), 40 - 1 + MathF.PI / 4) && !Inked(closed, 10, 10) && Inked(closed, 5, 10), $"a closed line has a hole, and inks {Area(closed)}");

var ring = Draw("<circle cx=\"10\" cy=\"10\" r=\"6\"/>");
Check(!Inked(ring, 10, 10) && Inked(ring, 16, 10) && Inked(ring, 10, 4) && Near(Area(ring), 12 * MathF.PI, 0.3f), $"a circle is a ring of {Area(ring)}");
var disc = Draw("<circle cx=\"10\" cy=\"10\" r=\"6\"/>", "fill=\"currentColor\"");
Check(Inked(disc, 10, 10) && Near(Area(disc), 36 * MathF.PI, 0.4f), $"a filled one a disc of {Area(disc)}");
var holed = Draw("<path d=\"M4 4h12v12h-12z M8 8h4v4h-4z\"/>", "fill=\"currentColor\" fill-rule=\"evenodd\"");
Check(!Inked(holed, 10, 10) && Near(Area(holed), 128), $"a shape in a shape is its hole, whichever way it goes, and {Area(holed)} is inked");
var both = Draw("<path d=\"M8 8h4v4h-4z\" fill=\"currentColor\"/><path d=\"M10 2v16\"/>");
Check(Inked(both, 10, 10) && Inked(both, 9, 9) && Inked(both, 10, 3), "a line over a filled shape takes nothing from it");

// An arc's two flags may be written with nothing between them and the number after.
var arc = Draw("<path d=\"M5.5 10a4.5 4.5 0 019 0\"/>");
Check(Inked(arc, 10, 5.5f) && !Inked(arc, 10, 14.5f) && Near(Area(arc), 4.5f * MathF.PI + MathF.PI / 4, 0.2f), $"half a circle, the upper one: {Area(arc)}");
var curve = Draw("<path d=\"M4 10c0-4 6-4 6 0s6 4 6 0\"/>");
Check(Inked(curve, 7, 7) && Inked(curve, 13, 13) && !Inked(curve, 7, 13), "a curve goes on as the mirror of the one before");
var curved = Draw("<path d=\"m10 16c3.314 0 6-2.686 6-6s-2.686-6-6-6-6 2.686-6 6 2.686 6 6 6z\"/>");
var apart = ring.Zip(curved, (a, b) => Math.Abs(a - b)).Max();
Check(apart < 26, $"a circle of four curves is as round as a circle: no pixel is {apart} of 255 apart");
var mirrored = Draw("<path d=\"m2 5h4\" transform=\"matrix(-1 0 0 1 20 0)\"/>");
Check(Inked(mirrored, 16, 5) && !Inked(mirrored, 4, 5) && Near(Area(mirrored), 4 + MathF.PI / 4), "a mirrored part is on the other side, and still inks");
var turned = Draw("<path d=\"m2 5h4\" transform=\"translate(8 2) rotate(90 4 5)\"/>");
Check(Inked(turned, 12, 5.5f) && Inked(turned, 12, 8.5f) && !Inked(turned, 10.5f, 7), "a turned part stands");
var dot = Draw("<path d=\"m10 10h0\"/>");
Check(Near(Area(dot), MathF.PI / 4, 0.05f), $"a line to where it starts is a dot: {Area(dot)}");

// For small sizes: less room around the drawing, and a wider pen.
var (margin, pen, larger) = (2, 1.5f, 21f / 17);
var small = Draw("<path d=\"m5 10h10\"/>", margin: margin, pen: pen);
Check(Inked(small, (10 - margin) * larger, (10.6f - margin) * larger) && !Inked(small, (10 - margin) * larger, (10.9f - margin) * larger), "a drawing without its margin fills more of its icon, with a wider pen where that is asked for");
Check(Near(Area(small), (10 * pen + MathF.PI * pen * pen / 4) * larger * larger, 0.1f), $"and inks {Area(small)}");
var full = Draw("<path d=\"M8 8h4v4h-4z\"/>", "fill=\"currentColor\"", pen: pen);
Check(Near(Area(full), 16), $"which leaves filled shapes as they are: {Area(full)}");

// The engine's own.
var engine = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().Single(item => item.Key == "EngineRoot").Value!;
var folder = Path.Combine(engine, "Data/Base/Icons");
var made = IconSet.Make(folder);
Check(made.Names.Count == Directory.GetFiles(folder, "*.svg", SearchOption.AllDirectories).Length && made.Names.Count > 400, $"every drawing is an icon: {made.Names.Count}");
Check(made.Font.AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(folder, IconSet.FontFile))), "the font in the repository is what its drawings make: run make-icon-font");
Check(made.Code == File.ReadAllText(Path.Combine(engine, IconSet.CodeFile)).ReplaceLineEndings("\n"), "and so are the names in the code");
var empty = made.Names.Where((_, index) => Area(Rasterize(made.Font, (char)(IconSet.First + index))) < 1).ToArray();
Check(empty.Length == 0, $"every icon inks something, and these do not: {string.Join(", ", empty)}");
using (var face = new Font(made.Font))
{
    Check(Enumerable.Range(0, made.Names.Count).All(index => face.Has(IconSet.First + index)), "the game interface's reader finds them all");
    var width = face.Measure(face.ScaleFor(20), "\uF000"u8);
    Check(Near(width, 20, 0.01f), $"and an icon is as wide as its text is high: {width}");
}
Console.WriteLine($"Fluxion.IconFontMaker: {checks} checks passed");
