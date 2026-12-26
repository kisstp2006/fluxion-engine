// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The renderer's stores that grow over several frames: what is in the larger one, once it has taken over, is to the bit
/// what was written, whenever it was; and a world drawn while they grow is drawn as one they had room for.</summary>
static class GrowingStores
{
    private const int MostFrames = 500;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var repeatable = SceneRenderer3D.Repeatable;
        // Else all of it is done in the frame it is begun in.
        SceneRenderer3D.Repeatable = false;
        try
        {
            ListInSteps(graphics.Device, check);
            FieldsInSteps(graphics, files, path, check);
            LayersInSteps(graphics.Device, check);
            BentAtRest(graphics, files, path, check);
            ShadowsAhead(graphics, files, path, check);
        }
        finally
        {
            SceneRenderer3D.Repeatable = repeatable;
        }
    }

    /// <summary>A list of many megabytes to which more comes while a larger buffer is filled, written in every way there is: item by
    /// item, in spans, straight through, by the scatter pass and by a pass alone.</summary>
    private static void ListInSteps(Device device, Action<bool, string> check)
    {
        const int First = 5_000_000, AFrame = 20_000, ByPass = 1000, Scattered = 500, SpanLength = 5000, GroupThreads = 64;
        var shaders = new ShaderLibrary3D(device);
        using var copy = new BufferCopy3D(device, shaders);
        var scatter = shaders.CreateCompute("scatter");
        using var list = new GpuList<uint>(device, "growing", 1, scatters: true, copy: copy);
        var random = new Random(1);
        var values = new uint[First];
        for (var at = 0; at < First; at++) values[at] = (uint)random.Next();
        list.Add(values);
        list.Upload();
        var commands = new CommandList(capacity: 16);
        var (grown, frames, longest, since) = (0, 0, 0, 0);
        while (grown < 3 && frames++ < MostFrames)
        {
            var last = list.Count;
            list.Add(values.AsSpan(0, AFrame));
            for (var one = 0; one < Scattered; one++) list.Set(random.Next(last), (uint)random.Next());
            var span = random.Next(last - SpanLength);
            for (var at = 0; at < SpanLength; at++) list[span + at] = (uint)(frames + at);
            list.Changed(span, SpanLength);
            var through = random.Next(last - SpanLength);
            for (var at = 0; at < SpanLength; at++) list[through + at] = (uint)(frames * 3 + at);
            list.WriteThrough(through, SpanLength);
            // A pass writes its items this frame, after what the frame uploads.
            var passed = random.Next(last / ByPass) * ByPass;
            if (list.Coming > 0) since++;
            list.WrittenByPass(passed, ByPass);
            if (list.Upload()) (grown, longest, since) = (grown + 1, Math.Max(longest, since), 0);
            if (list.ScatteredCount > 0)
            {
                var count = (uint)list.ScatteredCount;
                commands.Clear();
                commands.Barrier(list.Buffer, Access.Storage);
                commands.Barrier(list.Packed, Access.Storage);
                commands.Barrier(list.Targets, Access.Storage);
                commands.SetPipeline(scatter);
                commands.SetStorageBuffer(0, list.Buffer);
                commands.SetStorageBuffer(1, list.Packed, 0, count * sizeof(uint));
                commands.SetStorageBuffer(2, list.Targets, 0, count * sizeof(uint));
                commands.Dispatch((count + GroupThreads - 1) / GroupThreads);
                foreach (var buffer in (ReadOnlySpan<GpuBuffer>)[list.Buffer, list.Packed, list.Targets]) commands.Barrier(buffer, Access.Read);
                device.Submit(commands);
            }
            for (var at = 0; at < ByPass; at++) list[passed + at] = (uint)(frames * 7 + at);
            device.UpdateBuffer<uint>(list.Buffer, (nuint)passed * sizeof(uint), list.Items.Slice(passed, ByPass));
        }
        var read = new uint[list.Count];
        device.ReadBuffer(list.Buffer, 0, read.AsSpan());
        var wrong = Enumerable.Range(0, read.Length).Count(at => read[at] != list[at]);
        check(grown == 3 && longest > 1, $"{device.Backend}: a list of {list.Count} items grew {grown} times beside the frames, over {longest} of them at the most");
        check(wrong == 0, $"{device.Backend}: every item is in the larger buffer as it was last written ({wrong} are not)");
        device.Destroy(scatter);
    }

    /// <summary>Fields written before the deeper atlases are begun, while they are made and filled, and after.</summary>
    private static void FieldsInSteps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var device = graphics.Device;
        using var stage = new Stage(graphics, files, path);
        const uint Depth = 128, Deeper = 256, FieldSide = 32, Fields = (FieldAtlases3D.Side / FieldSide) * (FieldAtlases3D.Side / FieldSide);
        const int Voxels = (int)(FieldSide * FieldSide * FieldSide), SliceVoxels = (int)(FieldAtlases3D.Side * FieldAtlases3D.Side);
        var shaders = new ShaderLibrary3D(device);
        var linear = device.CreateSampler(Samplers3D.LinearOfFirst);
        using var atlases = new FieldAtlases3D(device, shaders, linear, Depth);
        atlases.MakeFirst();
        var random = new Random(2);
        var (distances, surfaces) = (new Half[SliceVoxels * Depth], new uint[SliceVoxels * Depth]);
        void Write(uint field, uint layer)
        {
            var region = new TextureRegion(0, field % 8 * FieldSide, field / 8 % 8 * FieldSide, layer * FieldSide, FieldSide, FieldSide, FieldSide);
            var (ownDistances, ownSurfaces) = (new Half[Voxels], new uint[Voxels]);
            for (var at = 0; at < Voxels; at++)
            {
                (ownDistances[at], ownSurfaces[at]) = ((Half)random.NextSingle(), (uint)random.Next());
                var (x, y, z) = ((uint)at % FieldSide, (uint)at / FieldSide % FieldSide, (uint)at / FieldSide / FieldSide);
                var place = ((region.Z + z) * FieldAtlases3D.Side + region.Y + y) * FieldAtlases3D.Side + region.X + x;
                (distances[place], surfaces[place]) = (ownDistances[at], ownSurfaces[at]);
            }
            atlases.Write(MemoryMarshal.AsBytes(ownDistances.AsSpan()), MemoryMarshal.AsBytes(ownSurfaces.AsSpan()), region);
        }
        for (var layer = 0u; layer < Depth / FieldSide; layer++)
            for (var field = 0u; field < Fields; field++) Write(field, layer);
        atlases.Grow(Deeper);
        var steps = 0;
        while (!atlases.Step(Depth, now: false) && steps < MostFrames)
        {
            steps++;
            Write((uint)random.Next((int)Fields), (uint)random.Next((int)(Depth / FieldSide)));
            device.Submit(new CommandList(capacity: 1));
            Thread.Sleep(1);
        }
        Write(3, 1);
        var (readDistances, readSurfaces, wrong) = (stage.Renderer.ReadVolume(atlases.Distances), new uint[SliceVoxels], 0);
        for (var slice = 0u; slice < Depth; slice++)
        {
            device.ReadTexture(atlases.Surfaces, MemoryMarshal.AsBytes(readSurfaces.AsSpan()), new Subresource(0, slice));
            var from = (int)slice * SliceVoxels;
            var same = true;
            for (var at = from; at < from + SliceVoxels; at++) same &= readDistances[at] == (float)distances[at];
            if (!same || !readSurfaces.AsSpan().SequenceEqual(surfaces.AsSpan(from, SliceVoxels))) wrong++;
        }
        check(steps > 1 && atlases.Depth == Deeper, $"{device.Backend}: the fields' atlases grew to {atlases.Depth} slices over {steps} frames");
        check(wrong == 0, $"{device.Backend}: every field is in the deeper atlases to the bit ({wrong} slices are not)");
        device.Destroy(linear);
    }

    /// <summary>Pictures coming one after another to the array of a device without a table.</summary>
    private static void LayersInSteps(Device device, Action<bool, string> check)
    {
        const int Side = 256, Layers = 60, TexelBytes = 4;
        var random = new Random(3);
        byte[][] Picture()
        {
            var levels = new List<byte[]>();
            for (var side = Side; side > 0; side /= 2)
            {
                var level = new byte[side * side * TexelBytes];
                random.NextBytes(level);
                levels.Add(level);
            }
            return [.. levels];
        }
        var layers = new List<byte[][]> { Picture() };
        using var array = new PictureLayers3D(device, layers, Side, Format.Rgba8Unorm);
        var changed = new List<int>();
        var (made, grown) = (default(Texture), 0);
        while (layers.Count < Layers)
        {
            layers.Add(Picture());
            var other = random.Next(layers.Count);
            layers[other] = Picture();
            changed.Add(other);
            array.Write(changed);
            if (array.Array != made) grown++;
            made = array.Array;
            device.Submit(new CommandList(capacity: 1));
            Thread.Sleep(1);
        }
        var wrong = 0;
        for (var layer = 0; layer < Layers; layer++)
            for (var level = 0; level < layers[layer].Length; level++)
            {
                var read = new byte[layers[layer][level].Length];
                device.ReadTexture(array.Array, read, new Subresource((uint)level, (uint)layer));
                if (!read.AsSpan().SequenceEqual(layers[layer][level])) wrong++;
            }
        check(grown > 2 && wrong == 0, $"{device.Backend}: the pictures' array was made larger {grown - 1} times, and has each level of its {Layers} layers to the bit ({wrong} are not)");
    }

    /// <summary>A bent mesh that stands still while others come: its bent vertices are only on the graphics card, and are in the larger
    /// buffer too.</summary>
    private static void BentAtRest(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Others = 40;
        using var stage = new Stage(graphics, files, path);
        var ball = Mesh3D.Sphere(1, 48, 24, stage.Colour("red", new(1, 0, 0, 1)));
        var joints = new ushort[ball.VertexCount * 4];
        for (var vertex = 0; vertex < ball.VertexCount; vertex++) joints[vertex * 4] = (ushort)(ball.Positions[vertex].Y > 0 ? 1 : 0);
        var weights = new Vector4[ball.VertexCount];
        Array.Fill(weights, Vector4.UnitX);
        var bent = stage.Place(stage.Mesh("bent", new Mesh3D(ball.Positions, ball.Normals, ball.Uvs, ball.Indices, ball.Surfaces) { Joints = joints, Weights = weights }), Vector3.Zero);
        var bones = stage.Deformations.Bones(bent.Id, 2);
        (bones[0], bones[1]) = (Matrix4x4.Identity, Matrix4x4.CreateTranslation(0.5f, 0, 0));
        var expected = stage.Draw(10);
        var vertices = stage.Renderer.Pool.Vertices;
        var (before, buffers) = (vertices.Buffer, 0);
        for (var other = 0; other < Others; other++)
        {
            stage.Place(stage.Mesh($"other {other}", Mesh3D.Torus(1 + other * 0.01f, 0.4f, 96, 48, stage.Colour("blue", new(0, 0, 1, 1)))), new Vector3(0, 0, 40 + other));
            stage.Draw();
            if (vertices.Buffer != before) buffers++;
            before = vertices.Buffer;
        }
        var drawn = stage.Draw(10);
        check(buffers > 1, $"{path}: the vertices' buffer was made larger {buffers} times");
        check(Limit.AtMost(Pictures.Differing(drawn, expected), 0), $"{path}: a bent mesh at rest is drawn as before the vertices' buffer grew");
    }

    /// <summary>A lamp that casts shadows where nobody looks has the shadows' atlas made, before the first shadow is seen.</summary>
    private static void ShadowsAhead(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("white", Vector4.One))), Vector3.Zero);
        stage.Draw(2);
        check(!stage.Renderer.HasShadowAtlas, $"{path}: a world without shadows has no atlas for them");
        stage.World.Spawn(new Transform3D { Position = new Vector3(0, 0, 500), Rotation = Quaternion.Identity, Scale = Vector3.One }, new PointLight3D { Range = 5 }, new Shadow3D());
        var frames = 0;
        while (!stage.Renderer.HasShadowAtlas && frames++ < MostFrames) stage.Draw();
        check(stage.Renderer.HasShadowAtlas && stage.Renderer.ShadowViews == 0, $"{path}: a lamp far off has it made in {frames} frames, though no shadow is drawn");
    }
}
