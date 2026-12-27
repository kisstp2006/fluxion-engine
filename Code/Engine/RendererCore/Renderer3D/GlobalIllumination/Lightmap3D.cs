// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Id;

namespace Fluxion.Renderer3D;

/// <summary>What a <see cref="LightmapGI3D"/> baked: the light from everywhere on the still meshes, as linear spherical
/// harmonics of the first order a texel (light from all round and its lean along x, y and z, for each of red, green
/// and blue: a surface's own normal map picks its share), over each instance's lightmap UVs placed in one picture; and
/// the probes of the world's <see cref="ProbeVolume3D"/>s as the bake lit them.</summary>
public sealed class Lightmap3D
{
    /// <summary>Half floats a texel of a plane, and the planes: twelve numbers a texel in all.</summary>
    public const int PlaneChannels = 4, Planes = 3;

    public Lightmap3D(int width, int height, Half[] coefficients, LightmapPlace3D[] places, LightmapVolume3D[] volumes)
    {
        if (coefficients.Length != width * height * PlaneChannels * Planes)
            throw new ArgumentException("a lightmap has three planes of four numbers a texel");
        (Width, Height, Coefficients, Places, Volumes) = (width, height, coefficients, places, volumes);
    }

    public int Width { get; }
    public int Height { get; }
    /// <summary>The three planes one after another, each row by row: in nits, the first plane's rgb light from all round
    /// and the red's lean along x; the second the green's and blue's along x and the red's and green's along y; the third
    /// the blue's along y and the red's, green's and blue's along z.</summary>
    public Half[] Coefficients { get; }
    /// <summary>Where each lightmapped instance's lightmap UVs are in the picture.</summary>
    public LightmapPlace3D[] Places { get; }
    public LightmapVolume3D[] Volumes { get; }

    /// <summary>What a lightmap file begins with, and the layout's number.</summary>
    private const uint Magic = 0x4D4C5846, Version = 1;

    /// <summary>The lightmap as a file: its size and planes, then its places and volumes, little-endian.</summary>
    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write(Width);
        writer.Write(Height);
        writer.Write(MemoryMarshal.AsBytes(Coefficients.AsSpan()));
        writer.Write(Places.Length);
        Span<byte> uuid = stackalloc byte[16];
        foreach (var place in Places)
        {
            place.Entity.WriteBytes(uuid);
            writer.Write(uuid);
            writer.Write(place.Scale.X);
            writer.Write(place.Scale.Y);
            writer.Write(place.Offset.X);
            writer.Write(place.Offset.Y);
        }
        writer.Write(Volumes.Length);
        foreach (var volume in Volumes)
        {
            volume.Entity.WriteBytes(uuid);
            writer.Write(uuid);
            writer.Write(volume.Corner.X);
            writer.Write(volume.Corner.Y);
            writer.Write(volume.Corner.Z);
            writer.Write(volume.Spacing);
            writer.Write(volume.CountX);
            writer.Write(volume.CountY);
            writer.Write(volume.CountZ);
            writer.Write(volume.Irradiance.Length);
            writer.Write(MemoryMarshal.AsBytes(volume.Irradiance.AsSpan()));
            writer.Write(volume.Visibility.Length);
            writer.Write(MemoryMarshal.AsBytes(volume.Visibility.AsSpan()));
            writer.Write(volume.Hits.Length);
            writer.Write(MemoryMarshal.AsBytes(volume.Hits.AsSpan()));
        }
    }

    /// <summary>A lightmap from what <see cref="Write"/> wrote.</summary>
    public static Lightmap3D Read(ReadOnlySpan<byte> bytes, string path)
    {
        var at = 0;
        int Int(ReadOnlySpan<byte> from)
        {
            var value = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(from[at..]);
            at += 4;
            return value;
        }
        float Float(ReadOnlySpan<byte> from)
        {
            var value = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(from[at..]);
            at += 4;
            return value;
        }
        T[] Array<T>(ReadOnlySpan<byte> from, int count) where T : unmanaged
        {
            var size = count * System.Runtime.CompilerServices.Unsafe.SizeOf<T>();
            var values = MemoryMarshal.Cast<byte, T>(from.Slice(at, size)).ToArray();
            at += size;
            return values;
        }
        Uuid Id(ReadOnlySpan<byte> from)
        {
            var value = new Uuid(from.Slice(at, 16));
            at += 16;
            return value;
        }
        try
        {
            if ((uint)Int(bytes) != Magic || (uint)Int(bytes) != Version) throw new InvalidDataException($"{path}: not a lightmap this engine reads");
            var (width, height) = (Int(bytes), Int(bytes));
            var coefficients = Array<Half>(bytes, width * height * PlaneChannels * Planes);
            var places = new LightmapPlace3D[Int(bytes)];
            for (var place = 0; place < places.Length; place++)
                places[place] = new LightmapPlace3D(Id(bytes), new Vector2(Float(bytes), Float(bytes)), new Vector2(Float(bytes), Float(bytes)));
            var volumes = new LightmapVolume3D[Int(bytes)];
            for (var volume = 0; volume < volumes.Length; volume++)
            {
                var entity = Id(bytes);
                var corner = new Vector3(Float(bytes), Float(bytes), Float(bytes));
                var spacing = Float(bytes);
                var (countX, countY, countZ) = (Int(bytes), Int(bytes), Int(bytes));
                var irradiance = Array<Half>(bytes, Int(bytes));
                var visibility = Array<Half>(bytes, Int(bytes));
                var hits = Array<Vector4>(bytes, Int(bytes));
                volumes[volume] = new LightmapVolume3D(entity, corner, spacing, countX, countY, countZ, irradiance, visibility, hits);
            }
            return new Lightmap3D(width, height, coefficients, places, volumes);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new InvalidDataException($"{path}: the lightmap ends early");
        }
    }
}

/// <summary>Reads lightmap files (<see cref="Lightmap3D.Write"/>).</summary>
internal sealed class LightmapLoader : ResourceLoader<Lightmap3D, Lightmap3D>
{
    public override bool Reloads(string part) => part.Length == 0;

    protected override Lightmap3D Decode(byte[] bytes, string path) => Lightmap3D.Read(bytes, path);

    protected override Lightmap3D Create(Lightmap3D decoded, string path) => decoded;
}

/// <summary>A lightmapped instance, by its entity's id: its lightmap UVs times <see cref="Scale"/> plus
/// <see cref="Offset"/> are its place in the lightmap, from nought to one across it.</summary>
public readonly record struct LightmapPlace3D(Uuid Entity, Vector2 Scale, Vector2 Offset);

/// <summary>A probe volume as baked, by its entity's id: its first probe's place and spacing, its probes along each
/// axis, and each probe's irradiance (an 8x8 octahedral block of light, the border kept, rgb in nits) and visibility
/// (a 16x16 block of the mean distance its rays went and that squared) one after another; and, for realtime, where
/// each ray met something, so it can be lit again as the lights are now.</summary>
public sealed record LightmapVolume3D(Uuid Entity, Vector3 Corner, float Spacing, int CountX, int CountY, int CountZ, Half[] Irradiance,
    Half[] Visibility, Vector4[] Hits);
