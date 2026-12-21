// SPDX-License-Identifier: MIT OR Apache-2.0
// compare-pictures <reference.png> <drawn.png> [difference.png]
//
// Two GPUs, or two builds of a renderer, do not draw the same pixels: a filter reads a texel more or less, an edge
// falls a pixel over. So a picture is held to a tolerance rather than to sameness: no more than half a percent of the
// pixels may differ by more than Far in any channel, and the mean difference may be no more than MeanMost. Where they
// differ is written red on grey to the third path, when one is given.
using Fluxion.Image;

const int Far = 32;
const double MostFar = 0.005;
const double MeanMost = 2.0;
const int BytesPerPixel = 4, ColourChannels = 3, Opaque = 255, Grey = 3;

if (args.Length < 2)
{
    Console.WriteLine("usage: compare-pictures <reference.png> <drawn.png> [difference.png]");
    return 2;
}
var reference = Image.DecodeFile(args[0]);
var drawn = Image.DecodeFile(args[1]);
if (reference.Width != drawn.Width || reference.Height != drawn.Height)
{
    Console.WriteLine($"FAILED: {reference.Width}x{reference.Height} against {drawn.Width}x{drawn.Height}");
    return 1;
}
var difference = args.Length > 2 ? new byte[reference.Pixels.Length] : null;
long farCount = 0, sum = 0;
var most = 0;
for (var at = 0; at < reference.Pixels.Length; at += BytesPerPixel)
{
    var pixelMost = 0;
    for (var channel = 0; channel < ColourChannels; channel++)
    {
        var apart = Math.Abs(reference.Pixels[at + channel] - drawn.Pixels[at + channel]);
        sum += apart;
        pixelMost = Math.Max(pixelMost, apart);
    }
    most = Math.Max(most, pixelMost);
    if (pixelMost > Far) farCount++;
    if (difference is null) continue;
    var shade = (byte)(reference.Pixels[at] / Grey);
    difference[at] = pixelMost > 0 ? (byte)Opaque : shade;
    difference[at + 1] = difference[at + 2] = pixelMost > 0 ? (byte)(Opaque - Math.Min(pixelMost * 4, Opaque)) : shade;
    difference[at + 3] = Opaque;
}
var pixels = Math.Max(reference.Pixels.Length / BytesPerPixel, 1);
var farShare = (double)farCount / pixels;
var mean = (double)sum / (pixels * ColourChannels);
var same = farShare <= MostFar && mean <= MeanMost;
Console.WriteLine($"{(same ? "same" : "FAILED")}: {farShare * 100:0.000}% of the pixels differ by more than {Far}, a mean of {mean:0.000}, at most {most}");
if (difference is not null) File.WriteAllBytes(args[2], Image.EncodePng(difference, reference.Width, reference.Height));
return same ? 0 : 1;
