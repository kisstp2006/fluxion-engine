// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.SampleMaker.TopDown.Garden;

namespace Fluxion.SampleMaker.TopDown;

/// <summary>All that is made for the starter "top-down".</summary>
internal static class TopDownFiles
{
    /// <summary>How the toys look into so many directions: a sheet of so many columns and rows, the first looking right and each a little further round.</summary>
    private const int Columns = 8, Rows = 3;
    /// <summary>What is drawn past the edges of a tile, so that nothing of the next one on the sheet is ever seen.</summary>
    private const int Past = 2;

    public static IEnumerable<(string File, byte[] Bytes)> All() =>
    [
        ("Assets/Cart.png", Turning(Toys.Cart(), 88)), ("Assets/Machine.png", Turning(Toys.Machine(), 112)), ("Assets/MachineLights.png", Turning(Toys.Machine(0xFFFFFF), 112, onlyLights: true)),
        ("Assets/Mouse.png", Turning(Toys.Mouse(), 104)), ("Assets/MouseLights.png", Turning(Toys.Mouse(), 104, onlyLights: true)),
        ("Assets/Tortoise.png", Turning(Toys.Tortoise(), 128)), ("Assets/TortoiseLights.png", Turning(Toys.Tortoise(), 128, onlyLights: true)),
        ("Assets/Toad.png", Turning(Toys.Toad(), 104)), ("Assets/ToadLights.png", Turning(Toys.Toad(), 104, onlyLights: true)),
        ("Assets/Key.png", new Photo(48, 48).Take(Toys.Key(), 0, 0, 48, 48, new(24, 27)).ToPng()),
        ("Assets/Ground.png", Ground()), ("Assets/Walls.png", Walls(isTop: false)), ("Assets/WallTops.png", Walls(isTop: true)),
        ("Assets/Lamp.png", new Photo(64, 112).Take(Lamp(), 0, 0, 64, 112, new(32, 92)).ToPng()),
        ("Assets/Hatch.png", new Photo(104, 104).Take(Hatch(), 0, 0, 104, 104, new(52, 54)).ToPng()),
        ("Assets/Lid.png", new Photo(80, 80).Take(Lid(), 0, 0, 80, 80, new(40, 42)).ToPng()),
        ("Assets/Well.png", new Photo(272, 288).Take(Well(), 0, 0, 272, 288, new(136, 152)).ToPng()),
        ("Assets/Halo.png", SmallPictures.Halo()), ("Assets/Shadow.png", SmallPictures.Shadow()), ("Assets/Ripple.png", SmallPictures.Ripple()), ("Assets/Spark.png", SmallPictures.Spark()),
        ("Assets/Flash.png", SmallPictures.Flash()), ("Assets/Bits.png", SmallPictures.Bits()), ("Assets/Smoke.png", SmallPictures.Smoke()),
        ("Assets/Hearts.png", SmallPictures.Hearts()), ("Assets/Heart.png", SmallPictures.HeartPickup()), ("Assets/Bolt.png", SmallPictures.BoltPickup()),
        ("Assets/Crosshair.png", SmallPictures.Crosshair()), ("Assets/Arrow.png", SmallPictures.Arrow()),
        ("template.png", Preview()),
        .. TopDownSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
    ];

    /// <summary>The picture of the starter: the machine shoots at a mouse.</summary>
    private static byte[] Preview()
    {
        const int side = 128;
        const float size = 0.86f, aim = 0.72f;
        var (sine, cosine) = MathF.SinCos(aim);
        var away = new Vector3(cosine, sine, 0);
        Vector3 machine = new(-29, -17, 0), mouse = new(36, 41, 0);
        Func<Solid, Solid> Placed(Vector3 at, float angle) => solid => Solids.Sized(Solids.Moved(Solids.Turned(solid, angle), at), size);
        var model = new Model()
            .Add(Toys.Cart(), Placed(machine, 0.25f)).Add(Toys.Machine(), Placed(machine, aim))
            .Add(Toys.Mouse(), Placed(mouse, MathF.PI + 0.5f)).Add(Toys.Key(), Placed(mouse + new Vector3(5, 2, 34), 0.9f));
        foreach (var far in (float[])[54, 66]) model.Add(0xFFE35A, Placed(machine + away * far + new Vector3(0, 0, 25), aim)(Solids.Egg(Vector3.Zero, new(5, 3, 3))), shines: true);
        return new Photo(side, side).Take(model, 0, 0, side, side, new(side / 2f)).ToPng();
    }

    private static byte[] Turning(Model toy, int side, bool onlyLights = false)
    {
        var photo = new Photo(side * Columns, side * Rows);
        for (var at = 0; at < Columns * Rows; at++)
        {
            var angle = at * MathF.Tau / (Columns * Rows);
            // What stands up leans up the picture, so its foot is a little below the middle.
            photo.Take(new Model().Add(toy, solid => Solids.Turned(solid, angle)), at % Columns * side, at / Columns * side, side, side, new(side / 2f, side / 2f + 8), onlyLights);
        }
        return photo.ToPng();
    }

    private static byte[] Ground()
    {
        const int pitch = Tile + 2 * Past;
        var photo = new Photo(pitch * GroundTiles.Columns, pitch * GroundTiles.Rows);
        for (var at = 0; at < GroundTiles.Columns * GroundTiles.Rows; at++)
        {
            var (column, row) = (at % GroundTiles.Columns, at / GroundTiles.Columns);
            photo.Take(GroundTiles.Tiled(column, row), column * pitch, row * pitch, pitch, pitch, new(pitch / 2f));
        }
        return photo.ToPng();
    }

    /// <summary>The walls in the first two rows and the hedges in the next two, one for each set of neighbours. Those of the tops are laid over all that walks,
    /// as far up the picture as a wall is seen high. The last row stays empty: with it a map says that something is in the way that it does not show.</summary>
    private static byte[] Walls(bool isTop)
    {
        const int pitch = Tile + 2 * Past, across = 8, count = 16;
        const int rise = (int)(WallHeight * Photo.Lean);
        var photo = new Photo(pitch * across, pitch * 5);
        for (var at = 0; at < 2 * count; at++)
        {
            var piece = at < count ? Wall((Sides)at) : Hedge((Sides)(at - count));
            var (left, top) = (at % across * pitch, at / across * pitch);
            if (isTop) photo.Take(piece, left, top, pitch, pitch, new(pitch / 2f, pitch / 2f + rise));
            else photo.Take(piece, left, top + pitch - Past - rise, pitch, rise + Past, new(pitch / 2f, rise - Tile / 2f));
        }
        return photo.ToPng();
    }
}
