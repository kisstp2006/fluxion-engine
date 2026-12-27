// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text;
using Fluxion.Core.Resources;

namespace Fluxion.Renderer3D;

/// <summary>How a real lamp's light is spread round it, as its maker measured it and an IES LM-63 file keeps it:
/// <see cref="Columns"/> samples down from the light's axis to straight behind it, in each of <see cref="Rows"/> ways
/// round it from its +x, each a share of the brightest. A point or spot light with one gives out as much light in all
/// as without, spread as the profile says.</summary>
public sealed class IesProfile
{
    /// <summary>The numbers before the angles: ten about the lamp and three about its ballast.</summary>
    private const int LampNumbers = 10, BallastNumbers = 3;
    public const int Rows = 32;
    public const int Columns = 64;
    private const float FullTurn = 360, HalfTurn = 180, QuarterTurn = 90;

    private IesProfile(float[] shares, float solidAngle, float peakCandela)
    {
        Shares = shares;
        SolidAngle = solidAngle;
        PeakCandela = peakCandela;
    }

    public string Name { get; init; } = "profile";
    /// <summary>Row by row, each a way round, from straight along the axis down to straight behind it.</summary>
    public float[] Shares { get; }
    /// <summary>The sphere's solid angle the profile's light would fill at its brightest: lumens over this are its
    /// peak's candela.</summary>
    public float SolidAngle { get; }
    /// <summary>The brightest the file says the lamp is, in candela.</summary>
    public float PeakCandela { get; }

    /// <summary>Where it is in each renderer's atlas of profiles.</summary>
    internal GpuPlaces Places;

    /// <summary>A profile from an LM-63 file's text: its photometry type C, the angles as the file lists them and the
    /// candela of every pair, made whole round the light by its symmetry.</summary>
    public static IesProfile Parse(string text, string name = "profile")
    {
        var lines = text.Replace("\r", "").Split('\n');
        var at = 0;
        while (at < lines.Length && !lines[at].TrimStart().StartsWith("TILT=", StringComparison.OrdinalIgnoreCase)) at++;
        if (at == lines.Length) throw new InvalidDataException($"{name}: an IES file says TILT= before its numbers");
        var tilt = lines[at].Trim()[5..].Trim();
        at++;
        var numbers = new List<float>();
        for (; at < lines.Length; at++)
            foreach (var word in lines[at].Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries))
                numbers.Add(float.Parse(word, NumberStyles.Float, CultureInfo.InvariantCulture));
        var read = 0;
        // A tilt given in the file is its angles and factors, before the lamp's numbers: skipped, as most renderers do.
        if (tilt.Equals("INCLUDE", StringComparison.OrdinalIgnoreCase))
        {
            read += 1;
            var tiltCount = (int)numbers[read++];
            read += tiltCount * 2;
        }
        var multiplier = numbers[read + 2];
        var verticalCount = (int)numbers[read + 3];
        var horizontalCount = (int)numbers[read + 4];
        read += LampNumbers + BallastNumbers;
        var vertical = numbers.GetRange(read, verticalCount).ToArray();
        read += verticalCount;
        var horizontal = numbers.GetRange(read, horizontalCount).ToArray();
        read += horizontalCount;
        if (numbers.Count < read + verticalCount * horizontalCount)
            throw new InvalidDataException($"{name}: an IES file with fewer candela than its angles ask for");
        var candela = numbers.GetRange(read, verticalCount * horizontalCount).ToArray();
        for (var index = 0; index < candela.Length; index++) candela[index] *= multiplier;
        return FromSamples(vertical, horizontal, candela, name);
    }

    /// <summary>A profile from candela at vertical angles (degrees down from the axis) for each horizontal one (degrees
    /// round it), each horizontal angle's vertical run after the one before.</summary>
    public static IesProfile FromSamples(ReadOnlySpan<float> vertical, ReadOnlySpan<float> horizontal, ReadOnlySpan<float> candela, string name = "profile")
    {
        var peak = 0f;
        foreach (var value in candela) peak = MathF.Max(peak, value);
        var shares = new float[Rows * Columns];
        var lastHorizontal = horizontal.Length > 0 ? horizontal[^1] : 0;
        for (var row = 0; row < Rows; row++)
        {
            var round = (row + 0.5f) / Rows * FullTurn;
            // The file's symmetry: one angle for all round, a quarter mirrored, a half mirrored, or all of it.
            var folded = lastHorizontal switch
            {
                <= 0 => 0,
                <= QuarterTurn => QuarterOf(round),
                <= HalfTurn => round <= HalfTurn ? round : FullTurn - round,
                _ => round,
            };
            for (var column = 0; column < Columns; column++)
            {
                var down = column / (float)(Columns - 1) * HalfTurn;
                var value = Sampled(vertical, horizontal, candela, down, folded);
                shares[row * Columns + column] = peak > 0 ? value / peak : 0;
            }
        }
        // The solid angle: each sample's share times the band of the sphere it stands for.
        var solidAngle = 0f;
        for (var row = 0; row < Rows; row++)
            for (var column = 0; column < Columns; column++)
            {
                var top = MathF.Max(column - 0.5f, 0) / (Columns - 1) * MathF.PI;
                var bottom = MathF.Min(column + 0.5f, Columns - 1) / (Columns - 1) * MathF.PI;
                solidAngle += shares[row * Columns + column] * (MathF.Cos(top) - MathF.Cos(bottom)) * (2 * MathF.PI / Rows);
            }
        return new IesProfile(shares, solidAngle, peak) { Name = name };
    }

    private static float QuarterOf(float round) => round switch
    {
        <= QuarterTurn => round,
        <= HalfTurn => HalfTurn - round,
        <= HalfTurn + QuarterTurn => round - HalfTurn,
        _ => FullTurn - round,
    };

    /// <summary>The candela at an angle down and round, between the file's samples.</summary>
    private static float Sampled(ReadOnlySpan<float> vertical, ReadOnlySpan<float> horizontal, ReadOnlySpan<float> candela, float down, float round)
    {
        var (verticalLow, verticalHigh, verticalPart) = Between(vertical, down);
        var (horizontalLow, horizontalHigh, horizontalPart) = Between(horizontal, round);
        var stride = vertical.Length;
        var low = candela[horizontalLow * stride + verticalLow];
        low += (candela[horizontalLow * stride + verticalHigh] - low) * verticalPart;
        var high = candela[horizontalHigh * stride + verticalLow];
        high += (candela[horizontalHigh * stride + verticalHigh] - high) * verticalPart;
        return low + (high - low) * horizontalPart;
    }

    /// <summary>The samples either side of an angle and how far it is between them; outside them, the nearest. A light
    /// measured only down to 90 degrees gives nothing past its last.</summary>
    private static (int Low, int High, float Part) Between(ReadOnlySpan<float> angles, float angle)
    {
        if (angles.Length <= 1 || angle <= angles[0]) return (0, 0, 0);
        for (var index = 1; index < angles.Length; index++)
            if (angle <= angles[index])
            {
                var span = angles[index] - angles[index - 1];
                return (index - 1, index, span > 0 ? (angle - angles[index - 1]) / span : 0);
            }
        return (angles.Length - 1, angles.Length - 1, 0);
    }
}

/// <summary>Reads an IES LM-63 file as a profile.</summary>
internal sealed class IesLoader : ResourceLoader<IesProfile, IesProfile>
{
    public override IReadOnlyList<string> Endings => [".ies"];
    public override bool Reloads(string part) => part.Length == 0;

    public override void Exchanged(IesProfile now, IesProfile before)
    {
        foreach (var atlas in before.Places.Tables) ((ProfileAtlas)atlas).Exchange(now, before);
    }

    protected override IesProfile Decode(byte[] bytes, string path) => IesProfile.Parse(Encoding.Latin1.GetString(bytes), path);

    protected override IesProfile Create(IesProfile decoded, string path) => decoded;
}
