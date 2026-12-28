// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>A picture's levels streamed by how finely the culling saw it: a board far away keeps only its picture's
/// coarsest levels; brought near it is made finer, within a budget below what every level takes, and drawn as the board
/// whose picture is kept whole is. Where the device has no picture table nothing is streamed.</summary>
static class StreamedPictures
{
    /// <summary>Frames for the rates to come back behind the GPU and the picture to be made again: some five, and room.</summary>
    private const int Side = 1024, CellShift = 5, Settling = 16;
    /// <summary>Near enough for the board's third level, as seen from the nearest of its meshlet's sphere.</summary>
    private const float Near = 4, Far = 200;
    /// <summary>Below the 5.6 MB of the picture's levels, above what its board near needs.</summary>
    private const long Budget = 2 << 20;
    /// <summary>How much more a near board keeps than a far one, at the least.</summary>
    private const int Finer = 8;
    /// <summary>How many of a skinned mesh's own units a metre is, where its node has a scale that its bones undo.</summary>
    private const float OwnUnits = 12;
    private const int SameDrawing = 4;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // The whole picture's board first: one renderer at a time holds the device's bindless room.
        byte[] whole;
        using (var kept = Staged(graphics, files, path, 0)) whole = Seen(kept, Near).Picture;
        using var streamed = Staged(graphics, files, path, Budget);
        var (_, far) = Seen(streamed, Far);
        if ((graphics.Device.Caps.Features & Fluxion.Rhi.Features.Bindless) == 0)
        {
            check(far.Pictures == 0, $"{path}: no picture is streamed without a picture table ({far})");
            return;
        }
        check(far.Pictures == 1 && Limit.Below(far.KeptBytes * Finer, far.WholeBytes) && far.Missing == 0,
            $"{path}: a picture far away keeps only its coarsest levels ({far})");
        var (picture, near) = Seen(streamed, Near);
        check(Limit.Above(near.KeptBytes, far.KeptBytes * Finer) && Limit.AtMost(near.KeptBytes, Budget) && near.Missing == 0,
            $"{path}: a picture near is made finer within the budget ({near})");
        var differing = Pictures.Differing(picture, whole);
        check(Limit.AtMost(differing, SameDrawing), $"{path}: a streamed picture near is drawn as the whole one ({differing} pixels differ)");
        Slanted(graphics, files, path, check);
        var (plain, own) = (Bent(graphics, files, path, 1), Bent(graphics, files, path, OwnUnits));
        check(own.KeptBytes == plain.KeptBytes && own.Missing == 0,
            $"{path}: a picture on a bent board is as fine whether its node or its bone makes the board that large ({own}, against {plain})");
    }

    /// <summary>What a near board keeps of its picture whose bone is scaled by <paramref name="bone"/> and whose node by as much less.</summary>
    private static PictureStreaming3D Bent(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float bone)
    {
        using var stage = Staged(graphics, files, path, Budget, skinned: true);
        foreach (var chunk in stage.World.Entities.Query<Transform3D, MeshInstance3D>())
        {
            chunk.Column<Transform3D>(0)[0].Scale = new Vector3(1 / bone);
            stage.Deformations.Bones(chunk.Entities[0], 1)[0] = Matrix4x4.CreateScale(bone);
        }
        return Seen(stage, Near).Stats;
    }

    /// <summary>A road to the horizon, whose lines the highest anisotropy keeps apart far off: no level it reads there is left out.</summary>
    private static void Slanted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int MostAnisotropy = 16;
        byte[] Road(long budget)
        {
            using var stage = Staged(graphics, files, path, budget);
            stage.Renderer.Anisotropy = MostAnisotropy;
            foreach (var chunk in stage.World.Entities.Query<Transform3D, MeshInstance3D>()) chunk.Column<Transform3D>(0)[0].Scale = new Vector3(5, 0.5f, 100);
            stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 1.5f, 95);
            return stage.Draw(Settling);
        }
        var (streamed, whole) = (Road(Budget * 2), Road(0));
        var differing = Pictures.Differing(streamed, whole);
        check(Limit.AtMost(differing, SameDrawing), $"{path}: a streamed picture on a road is as sharp as the whole one ({differing} pixels differ)");
    }

    /// <summary>A board with a checked picture of 1024 texels a side, its levels streamed within
    /// <paramref name="budget"/> bytes, or kept whole for none; with <paramref name="skinned"/>, one that hangs from a bone.</summary>
    private static Stage Staged(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, long budget, bool skinned = false)
    {
        var stage = new Stage(graphics, files, path);
        stage.Renderer.TextureBudget = budget;
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < Side * Side; at++)
        {
            var (across, down) = (at % Side, at / Side);
            var light = ((across >> CellShift) + (down >> CellShift)) % 2 == 0;
            (texels[at * 4], texels[at * 4 + 1], texels[at * 4 + 2], texels[at * 4 + 3]) =
                ((byte)(light ? 230 : 40), (byte)(across * 255 / Side), (byte)(down * 255 / Side), 255);
        }
        var checks = stage.Resources.Add("checks", Picture.FromRgba(Side, Side, texels));
        var look = stage.Resources.Add("checked", new Material { Name = "checked", Picture = checks });
        var board = Mesh3D.Box(new Vector3(2, 2, 0.2f), look);
        if (skinned)
        {
            const int jointsAVertex = 4;
            var weights = new Vector4[board.VertexCount];
            Array.Fill(weights, Vector4.UnitX);
            board = new Mesh3D(board.Positions, board.Normals, board.Uvs, board.Indices, board.Surfaces) { Joints = new ushort[board.VertexCount * jointsAVertex], Weights = weights };
        }
        stage.Place(stage.Mesh("board", board), Vector3.Zero);
        return stage;
    }

    /// <summary>The board from <paramref name="distance"/> in front, once the streaming has settled, and what it kept.</summary>
    private static (byte[] Picture, PictureStreaming3D Stats) Seen(Stage stage, float distance)
    {
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, distance);
        var picture = stage.Draw(Settling);
        return (picture, stage.Renderer.TextureStreaming);
    }
}
