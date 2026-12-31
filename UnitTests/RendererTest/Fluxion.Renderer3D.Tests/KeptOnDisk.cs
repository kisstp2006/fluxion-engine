// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Pictures that get brighter from row to row, written as their side's length.</summary>
public sealed class RowPictures : Fluxion.Core.Graphics.PictureFormat
{
    /// <summary>How many it decoded.</summary>
    public static int Decoded;

    public override IReadOnlyList<string> Endings => [".rows"];

    public override Fluxion.Image.DecodedImage Decode(ReadOnlySpan<byte> file)
    {
        Interlocked.Increment(ref Decoded);
        var side = int.Parse(file, System.Globalization.CultureInfo.InvariantCulture);
        var pixels = new byte[side * side * 4];
        for (var at = 0; at < pixels.Length; at++) pixels[at] = at % 4 == 3 ? byte.MaxValue : (byte)(at / 4 / side * byte.MaxValue / (side - 1));
        return new(side, side, pixels);
    }
}

/// <summary>Pictures compressed once, meshes cut once and their distance fields made once, read back from
/// disk by the next run as they were made.</summary>
static class KeptOnDisk
{
    private const int Side = 16;

    /// <summary>A folder of this run's own: the tests of several graphics APIs run side by side.</summary>
    private static string FolderOf(string kind) => Path.Combine(Path.GetTempPath(), $"fluxion-kept-{kind}-{Environment.ProcessId}");

    public static void Meshes(Action<bool, string> check)
    {
        var folder = FolderOf("meshlets");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        var shared = MeshletCache.Disk.Folder;
        MeshletCache.Disk.Folder = folder;
        try
        {
            var sphere = Mesh3D.Sphere(1, 48, 24);
            ImportedModel Model(ImportFlags flags) => ImportedModel.FromMesh(sphere.Positions, sphere.Normals, sphere.Uvs, sphere.Indices, [], flags);
            using var whole = Model(ImportFlags.Meshlets | ImportFlags.ClusterLod);
            var imported = ModelMeshes3D.Prepare(whole).Meshes;
            check(!Directory.Exists(folder), "meshlets the importer cut already are taken as they are");
            using var first = Model(ImportFlags.None);
            var cut = ModelMeshes3D.Prepare(first).Meshes;
            check(Alike(imported, cut) && Directory.GetFiles(folder).Length > 0, "a mesh cut for the renderer is cut as the importer does, and kept");
            using var second = Model(ImportFlags.None);
            var kept = ModelMeshes3D.Prepare(second).Meshes;
            check(Alike(imported, kept) && second.Meshes[0].Meshlets.IsEmpty, "and is the same read back, without being cut");
            using var third = Model(ImportFlags.None);
            var inMemory = ModelMeshes3D.Prepare(third, inMemory: true).Meshes;
            check(Alike(imported, inMemory) && inMemory[0].MeshletBytes == imported[0].MeshletBytes && kept[0].MeshletBytes == 0 && cut[0].MeshletBytes == 0,
                  "in the program's own memory where it is asked for, else the system's to bring in and let go");
        }
        finally
        {
            MeshletCache.Disk.Folder = shared;
            // The files are given back with the meshes.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Directory.Delete(folder, recursive: true);
        }

        static bool Alike(IReadOnlyList<Mesh3D> ones, IReadOnlyList<Mesh3D> others) =>
            ones.Count == others.Count && ones.Zip(others).All(pair =>
                Bytes<Meshlet3D>(pair.First.Meshlets).SequenceEqual(Bytes<Meshlet3D>(pair.Second.Meshlets))
                && pair.First.MeshletVertices.SequenceEqual(pair.Second.MeshletVertices) && pair.First.MeshletTriangles.SequenceEqual(pair.Second.MeshletTriangles));

        static ReadOnlySpan<byte> Bytes<T>(ReadOnlySpan<T> list) where T : unmanaged => System.Runtime.InteropServices.MemoryMarshal.AsBytes(list);
    }

    public static void Fields(Action<bool, string> check)
    {
        var folder = FolderOf("fields");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        var shared = MeshFieldCache.Disk.Folder;
        MeshFieldCache.Disk.Folder = folder;
        try
        {
            int Kept() => Directory.Exists(folder) ? Directory.GetFiles(folder).Length : 0;
            Mesh3D Ball(bool fromFile)
            {
                var ball = Mesh3D.Sphere(1, 24, 12);
                // Two surfaces, for the voxels to tell apart.
                var half = ball.Indices.Length / 6 * 3;
                return new Mesh3D(ball.Positions, ball.Normals, ball.Uvs, ball.Indices,
                                  [new MeshSurface3D(0, half, default), new MeshSurface3D(half, ball.Indices.Length - half, default)]) { FromFile = fromFile };
            }
            bool[] oneSided = [false, false], twoSided = [true, true];
            var expected = MeshDistanceField3D.Make(Ball(false), oneSided)!;
            check(Alike(expected, MeshFieldCache.FieldOf(Ball(false), oneSided)) && Kept() == 0, "the field of a mesh made in code is not kept");
            check(Alike(expected, MeshFieldCache.FieldOf(Ball(true), oneSided)) && Kept() == 1, "that of a file's mesh is kept on disk");
            check(Alike(expected, MeshFieldCache.FieldOf(Ball(true), oneSided)) && Kept() == 1, "and is the same read back");
            check(!Alike(expected, MeshFieldCache.FieldOf(Ball(true), twoSided)) && Kept() == 2, "with both faces shown it is another field");
            var finer = Ball(true);
            finer.DistanceFieldDetail = 2;
            var fine = MeshFieldCache.FieldOf(finer, oneSided)!;
            check(fine.Voxel.X < expected.Voxel.X * 0.6f && Kept() == 3 && Alike(fine, MeshFieldCache.FieldOf(finer, oneSided)) && Kept() == 3,
                $"asked twice as fine it is another field, kept beside the usual ({fine.Voxel.X:F3} against {expected.Voxel.X:F3} a voxel)");
            finer.DistanceFieldDetail = 1000;
            var finest = MeshDistanceField3D.Make(finer, oneSided)!;
            check(Math.Max(finest.Width, Math.Max(finest.Height, finest.Depth)) <= MeshDistanceField3D.MostVoxels, $"and never finer than the shaders read ({finest.Width} across)");
            foreach (var file in Directory.GetFiles(folder)) File.WriteAllBytes(file, File.ReadAllBytes(file)[..^1]);
            var (small, large) = (expected.FinerFor(1), expected.FinerFor(100));
            check(small is null && large is { } widest && MeshDistanceField3D.Make(Ball(true), oneSided, widest)! is var closer && closer.Cube < expected.Cube * 0.75f
                  && closer.FinerFor(100) is null, $"a mesh drawn a hundred times as large is worth a finer field, and that no finer one: {expected.Cube}, {large}");
            var again = MeshFieldCache.FieldOf(Ball(true), oneSided)!;
            check(Alike(expected, again), "one cut short on disk is made again");
            var numbers = again.Surfaces.AsSpan().ToArray().Select(word => word / (MeshDistanceField3D.PictureShift * MeshDistanceField3D.PictureShift)).Distinct().Order();
            check(numbers.SequenceEqual([0u, 1u]), "and its voxels name the two surfaces of the mesh");
        }
        finally
        {
            MeshFieldCache.Disk.Folder = shared;
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }

        static bool Alike(MeshDistanceField3D one, MeshDistanceField3D? other)
        {
            if (other is null) return false;
            var alike = (one.Width, one.Height, one.Depth, one.Corner, one.Voxel, one.Deepest) == (other.Width, other.Height, other.Depth, other.Corner, other.Voxel, other.Deepest)
                && one.Distances.AsSpan().SequenceEqual(other.Distances.AsSpan()) && one.Surfaces.AsSpan().SequenceEqual(other.Surfaces.AsSpan());
            GC.KeepAlive((one, other));
            return alike;
        }
    }

    /// <summary>What the smaller levels of a picture are, and that its blocks are the same however the work was shared out.</summary>
    public static void LevelsMade(Action<bool, string> check)
    {
        const int Black = unchecked((int)0xFF000000), White = -1, HalfTheLight = 188, HalfTheByte = 128;
        static byte[] Texels(int width, int height, Func<int, int, int> of)
        {
            var texels = new byte[width * height * 4];
            var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(texels.AsSpan());
            for (var at = 0; at < words.Length; at++) words[at] = of(at % width, at / width);
            return texels;
        }
        var board = Texels(Side, Side, (x, y) => ((x + y) & 1) == 0 ? Black : White);
        var colours = Picture.FromRgba(Side, Side, board);
        check(colours.Levels[1..].All(level => level.AsSpan(0, 4).SequenceEqual((byte[])[HalfTheLight, HalfTheLight, HalfTheLight, 255])), $"black and white from afar give half the light: {colours.Levels[1][0]}");
        var numbers = Picture.FromRgba(Side, Side, board, linear: true);
        check(numbers.Levels[1..].All(level => level[0] == HalfTheByte), $"numbers are averaged as they are: {numbers.Levels[1][0]}");

        // Leaning to the left and to the right by the same: from afar straight up, and as long as before.
        const int Left = unchecked((int)0xFFDA8025), Right = unchecked((int)0xFFDA80DA);
        var normals = Picture.FromRgba(Side, Side, Texels(Side, Side, (x, _) => (x & 1) == 0 ? Left : Right), PictureSampling.Smooth, PictureUse.Normal);
        check(normals.Levels[1].AsSpan(0, 3) is [>= 126 and <= 129, >= 126 and <= 129, >= 254], $"normals stay whole ones: {string.Join(" ", normals.Levels[1][..3])}");

        // Sides that are no power of two and no whole number of the pieces that the work is shared out in.
        const int Width = 132, Height = 76;
        var picture = Picture.FromRgba(Width, Height, Texels(Width, Height, (x, y) => (x * 73856093 ^ y * 19349663) | Black));
        var blocks = PictureLevelsMade.Blocks(TextureFormat.Bc7, picture.Levels, Width, Height);
        for (var level = 0; level < blocks.Length; level++)
        {
            var (across, down) = (Math.Max(Width >> level, 1), Math.Max(Height >> level, 1));
            var whole = new byte[ImportedModel.CompressedSize(TextureFormat.Bc7, across, down)];
            ImportedModel.Compress<byte>(TextureFormat.Bc7, picture.Levels[level], across, down, whole);
            check(whole.AsSpan().SequenceEqual(blocks[level]), $"level {level} is the same made in pieces");
        }
    }

    public static void Pictures(Action<bool, string> check)
    {
        var folder = FolderOf("pictures");
        if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        Directory.CreateDirectory(folder);
        var shared = PictureCache.Disk.Folder;
        var cache = Path.Combine(folder, "cache");
        PictureCache.Disk.Folder = cache;
        try
        {
            var texels = new byte[Side * Side * 4];
            for (var at = 0; at < texels.Length; at++) texels[at] = (byte)(at * 7 % 256);
            File.WriteAllBytes(Path.Combine(folder, "picture.png"), Fluxion.Image.Image.EncodePng(texels, Side, Side));
            using var files = new GameFiles(folder, Path.Combine(folder, "user"));
            Picture Read(PictureUse use, bool forArray = false) => new PictureFiles(files, new PictureLimits(InMemory: true)) { ForArray = forArray }.Read("res://picture.png", use);
            int Kept() => Directory.GetFiles(cache).Length;

            var first = Read(PictureUse.Colour);
            check(Kept() == 1 && first.Source is null, "a picture made from its file is kept on disk, and the file is let go");
            var again = Read(PictureUse.Colour);
            check(Same(first, again) && Kept() == 1 && again.Name == first.Name, "and is the same read back from there");
            check(Read(PictureUse.Normal).Format != first.Format && Kept() == 2, "another use of the file is another picture");

            using (var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256))
            {
                hash.AppendData(files.ReadBytes("res://picture.png"));
                hash.AppendData("Colour 2"u8);
                var key = Convert.ToHexString(hash.GetHashAndReset());
                check(Directory.GetFiles(cache, "*", SearchOption.AllDirectories).Any(file => Path.GetFileName(file).StartsWith(key, StringComparison.OrdinalIgnoreCase)),
                      $"under the name earlier runs kept it by: {key} among {string.Join(", ", Directory.GetFiles(cache).Select(Path.GetFileName))}");
            }

            // How it is brought in, as its .import and the project say.
            Picture As(string import, PictureLimits limits = default, PictureFilter filter = PictureFilter.Project)
            {
                files.Lay("res://picture.png.import", System.Text.Encoding.UTF8.GetBytes(import));
                return new PictureFiles(files, limits with { InMemory = true }).Read("res://picture.png", PictureUse.Colour, filter);
            }
            check(Same(first, As("""{ "filter": "nearest", "wrap": "clamp", "max_size": 4096 }""", new PictureLimits(MaxSize: Side))) && Kept() == 2, "what changes no texel compresses nothing again");
            check(As("""{ "filter": "nearest", "wrap": "clamp" }""").Sampling == (PictureSampling.Nearest | PictureSampling.ClampU | PictureSampling.ClampV)
                  && As("""{ "filter": "nearest" }""", filter: PictureFilter.Linear).Sampling == PictureSampling.Smooth, "it is read as its import says, unless its material does");
            var plain = As("""{ "compression": "uncompressed" }""");
            check(plain.Format == Format.Rgba8UnormSrgb && plain.Levels[0].AsSpan().SequenceEqual(Fluxion.Image.Image.Decode(files.ReadBytes("res://picture.png")).Pixels) && Kept() == 3, $"kept uncompressed, beside the compressed one: {plain.Format} {Kept()}");
            check(Same(plain, As("{}", new PictureLimits(Uncompressed: true))) && Same(first, As("""{ "compression": "compressed" }""", new PictureLimits(Uncompressed: true))) && Kept() == 3,
                  "as the project says where the picture does not");
            var small = As("""{ "max_size": 8 }""");
            check((small.Width, small.Height, small.Levels.Length) == (8, 8, first.Levels.Length - 1) && Kept() == 4, $"no larger than its import allows: {small.Width} x {small.Height}");
            check(Same(small, As("{}", new PictureLimits(MaxSize: 8))) && As("""{ "max_size": 4 }""", new PictureLimits(MaxSize: 8)).Width == 4 && Kept() == 5, "or the project");
            files.Lay("res://picture.png.import", null);

            LeftToTheSystem(new PictureFiles(files), first, check);
            // The files are given back with the pictures.
            GC.Collect();
            GC.WaitForPendingFinalizers();

            var before = Kept();
            var layered = Read(PictureUse.Colour, forArray: true);
            check(layered is { Layer: [{ Length: MaterialTable.DefaultLayerSide * MaterialTable.DefaultLayerSide * 4 }, ..], Source: not null } && Kept() == before + 1,
                  "for a renderer with no table its layer is kept too");

            // A format of the game's own: compressed, kept and given back as the engine's are, and its layer too.
            File.WriteAllText(Path.Combine(folder, "rows.rows"), $"{Side}");
            Picture Rows(bool forArray = false) => new PictureFiles(files, new PictureLimits(InMemory: true)) { ForArray = forArray }.Read("res://rows.rows", PictureUse.Colour);
            before = Kept();
            var rows = Rows();
            check(rows.Format == Format.Bc7RgbaUnormSrgb && rows.Width == Side && Same(rows, Rows()) && Kept() == before + 1 && RowPictures.Decoded == 1, $"a picture of the game's own kind is compressed and kept once: {rows.Format} {RowPictures.Decoded}");
            var shrunk = MaterialTable.LayerOf(Rows(forArray: true), 16);
            check(shrunk[0].Length == 16 * 16 * 4 && shrunk[0][0] == 0 && shrunk[0][^4] > 200 && shrunk[0][3] == 255, $"and read for a renderer with no table, of another side too: {shrunk[0][0]} to {shrunk[0][^4]}");

            byte[] blackAndWhite = [0, 0, 0, 255, 255, 255, 255, 255, 255, 255, 255, 255, 0, 0, 0, 255];
            byte MiddleAs(Format format) => MaterialTable.LayerOf(new Picture(2, 2, format, [blackAndWhite]), 2)[1][0];
            check(MiddleAs(Format.Rgba8Unorm) is 127 or 128 && MiddleAs(Format.Rgba8UnormSrgb) is 187 or 188,
                  $"in its smaller levels numbers are averaged as numbers, colours as light: {MiddleAs(Format.Rgba8Unorm)} {MiddleAs(Format.Rgba8UnormSrgb)}");

            foreach (var file in Directory.GetFiles(cache)) File.WriteAllBytes(file, File.ReadAllBytes(file)[..^1]);
            check(Same(first, Read(PictureUse.Colour)), "one cut short on disk is made again");
        }
        finally
        {
            PictureCache.Disk.Folder = shared;
            Directory.Delete(folder, recursive: true);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void LeftToTheSystem(PictureFiles files, Picture first, Action<bool, string> check)
        {
            var left = files.Read("res://picture.png", PictureUse.Colour);
            check(first.Kept.OwnBytes == first.Levels.Sum(level => (long)level.Length) && left.Kept.OwnBytes == 0, "unless the project keeps them in memory, its levels are the system's to bring in and let go");
            check(Same(first, left) && Enumerable.Range(0, left.Kept.Count).All(level => left.Kept[level].SequenceEqual(first.Levels[level])), "and are the same");
            GC.KeepAlive(left);
        }

        static bool Same(Picture one, Picture other) =>
            one.Width == other.Width && one.Height == other.Height && one.Format == other.Format && one.Levels.Length == other.Levels.Length
            && one.Levels.Zip(other.Levels).All(pair => pair.First.AsSpan().SequenceEqual(pair.Second));
    }
}
