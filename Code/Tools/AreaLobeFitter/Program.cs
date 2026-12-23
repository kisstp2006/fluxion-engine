// SPDX-License-Identifier: MIT OR Apache-2.0
// fit-area-lobes <AreaLobes3D.cs> [shape weight]
//
// Fits the linearly transformed cosines (Heitz et al. 2016) the 3D renderer's area lights see their gloss through, and
// writes them as the table in AreaLobes3D.cs. For each way a surface is seen from and each roughness, the cosine's
// transform is chosen so that the share of the light it gives over each region of the hemisphere is GGX's, and with
// Heitz's cubic error over every way, to keep the lobe's shape where it is smaller than a region. Region by
// region, rather than by Heitz's cubic error alone, so that a rough lobe's light near the horizon on the viewer's side
// is not given up for a closer fit at its peak. The roughest cells start each from the one seen less steeply, the
// first from a round cosine narrowed to the lobe, and every other cell from the one a step rougher in its row.
using System.Globalization;
using Fluxion.AreaLobeFitter;

const double DefaultShapeWeight = 3;

if (args.Length < 1)
{
    Console.WriteLine("usage: fit-area-lobes <AreaLobes3D.cs> [shape weight]");
    return 2;
}
var shapeWeight = args.Length > 1 ? double.Parse(args[1], CultureInfo.InvariantCulture) : DefaultShapeWeight;
var table = new LobeTable();
var worst = new double[LobeTable.Side];
const int Roughest = LobeTable.Side - 1;
for (var row = 0; row < LobeTable.Side; row++) Fit(row, Roughest, row == 0 ? TransformedCosine.RoundStart : table[row - 1, Roughest]);
Parallel.For(0, LobeTable.Side, row =>
{
    for (var column = Roughest - 1; column >= 0; column--) Fit(row, column, table[row, column + 1]);
});
for (var row = 0; row < LobeTable.Side; row++) Console.WriteLine($"n.v {LobeTable.ViewCosineOf(row):0.000}: worst region {worst[row]:P0}");
Console.WriteLine($"worst region over the table: {worst.Max():P0}");
File.WriteAllText(args[0], table.Source(), new System.Text.UTF8Encoding(false));
return 0;

void Fit(int row, int column, TransformedCosine start)
{
    var fit = new LobeFit(new GlossLobe(LobeTable.AlphaOf(column), LobeTable.ViewCosineOf(row)), shapeWeight);
    var fitted = table[row, column] = fit.Minimised(start);
    worst[row] = Math.Max(worst[row], fit.WorstRegion(fitted));
}
