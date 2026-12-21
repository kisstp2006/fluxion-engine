// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;

namespace Fluxion.AreaLobeFitter;

/// <summary>The fitted cells, a row for each way a surface is seen from (by sqrt(1 - n.v)) and a column for each
/// roughness, and the C# they are written as.</summary>
internal sealed class LobeTable
{
    public const int Side = 20;
    public const double LeastRoughness = 0.045;
    private const double LeastViewCosine = 1e-3;
    private const int CellsPerLine = 4;

    private readonly TransformedCosine[] _cells = new TransformedCosine[Side * Side];

    public TransformedCosine this[int row, int column]
    {
        get => _cells[row * Side + column];
        set => _cells[row * Side + column] = value;
    }

    public static double AlphaOf(int column)
    {
        var roughness = LeastRoughness + (1 - LeastRoughness) * column / (Side - 1);
        return roughness * roughness;
    }

    public static double ViewCosineOf(int row)
    {
        var share = row / (double)(Side - 1);
        return Math.Max(1 - share * share, LeastViewCosine);
    }

    /// <summary>AreaLobes3D.cs as the 3D renderer keeps it, with these cells.</summary>
    public string Source()
    {
        var text = new StringBuilder();
        text.Append("""
            // SPDX-License-Identifier: MIT OR Apache-2.0
            namespace Fluxion.Renderer3D;

            /// <summary>The linearly transformed cosines (Heitz et al. 2016) area lights' gloss is seen through, as the
            /// area lobe fitter (Code/Tools/AreaLobeFitter) fits them to GGX region by region over the hemisphere, which writes
            /// this file: for each way a surface is seen from (a row, by sqrt(1 - n.v)) and each roughness (across it, from
            /// <see cref="LeastRoughness"/> to one), a * alpha, b * alpha, c * alpha and d of the transform (a 0 b) (0 c 0)
            /// (d 0 1). The shaders' lights.fxs reads them from a texture of floats <see cref="Side"/> square.</summary>
            internal static class AreaLobes3D
            {

            """);
        text.Append(CultureInfo.InvariantCulture, $"    public const int Side = {Side};\n");
        text.Append(CultureInfo.InvariantCulture, $"    public const float LeastRoughness = {LeastRoughness}f;\n\n");
        text.Append("    public static ReadOnlySpan<float> Table =>\n    [\n");
        for (var first = 0; first < _cells.Length; first += CellsPerLine)
        {
            var numbers = _cells.Skip(first).Take(CellsPerLine).SelectMany(cell => cell.Numbers()).Select(Written);
            text.Append("        ").Append(string.Join(", ", numbers)).Append(",\n");
        }
        text.Append("    ];\n}\n");
        return text.ToString().Replace("\r\n", "\n");
    }

    private static string Written(double number)
    {
        var rounded = Math.Round(number, 6);
        var written = (rounded == 0 ? 0 : rounded).ToString("0.0#####", CultureInfo.InvariantCulture);
        return written + "f";
    }
}
