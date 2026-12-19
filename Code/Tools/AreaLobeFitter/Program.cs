// SPDX-License-Identifier: MIT OR Apache-2.0
// fit-area-lobes <AreaLobes3D.cs> [shape weight]
//
// Fits the linearly transformed cosines (Heitz et al. 2016) the 3D renderer's area lights see their gloss through, and
// writes them as the table in AreaLobes3D.cs. For each way a surface is seen from and each roughness, the cosine's
// transform is chosen so that the share of the light it gives over each region of the hemisphere is GGX's, and with
// Heitz's cubic error over every way, to keep the lobe's shape where it is smaller than a region. Region by
// region, rather than by Heitz's cubic error alone, so that a rough lobe's light near the horizon on the viewer's side
// is not given up for a closer fit at its peak. Each cell starts from the one seen less steeply at its roughness, the
// first row from a round cosine narrowed to the lobe.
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
var worstAfter = 0.0;
for (var row = 0; row < LobeTable.Side; row++)
{
    var rowWorst = new double[LobeTable.Side];
    // A row's cells start from the row before, so a row's cells are fitted together and the rows in turn.
    Parallel.For(0, LobeTable.Side, column =>
    {
        var lobe = new GlossLobe(LobeTable.AlphaOf(column), LobeTable.ViewCosineOf(row));
        var fit = new LobeFit(lobe, shapeWeight);
        var fitted = fit.Minimised(row == 0 ? TransformedCosine.RoundStart : table[row - 1, column]);
        rowWorst[column] = fit.WorstRegion(fitted);
        table[row, column] = fitted;
    });
    worstAfter = Math.Max(worstAfter, rowWorst.Max());
    Console.WriteLine($"n.v {LobeTable.ViewCosineOf(row):0.000}: worst region {rowWorst.Max():P0}");
}
Console.WriteLine($"worst region over the table: {worstAfter:P0}");
File.WriteAllText(args[0], table.Source(), new System.Text.UTF8Encoding(false));
return 0;
