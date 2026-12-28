// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Platformer;

/// <summary>All that is made for the starter "platformer".</summary>
internal static class PlatformerFiles
{
    public static IEnumerable<(string File, byte[] Bytes)> All() =>
    [
        ("Assets/Runner.png", BeingPictures.Runner()), ("Assets/Beetle.png", BeingPictures.Beetle()),
        ("Assets/Coin.png", ThingPictures.Coin()), ("Assets/Puffs.png", ThingPictures.Puffs()), ("Assets/Spring.png", ThingPictures.Spring()),
        ("Assets/Platform.png", ThingPictures.Platform()), ("Assets/Flag.png", ThingPictures.Flag()), ("Assets/Door.png", ThingPictures.Door()),
        ("Assets/Sign.png", ThingPictures.Sign()), ("Assets/Ground.png", GroundPictures.Sheet()),
        ("Assets/Sky.png", AirPictures.Sky()), ("Assets/EveningSky.png", AirPictures.EveningSky()), ("Assets/Sun.png", AirPictures.Sun()), ("Assets/Clouds.png", AirPictures.Clouds()),
        ("Assets/Depth.png", AirPictures.Depth()), ("Assets/Shadow.png", AirPictures.Shadow()), ("Assets/Iris.png", AirPictures.Iris()),
        ("Assets/Mill.png", SceneryPictures.Mill()), ("Assets/Sails.png", SceneryPictures.Sails()),
        ("Assets/FarHills.png", SceneryPictures.Far()), ("Assets/Hills.png", SceneryPictures.Middle()),
        ("Assets/Wood.png", SceneryPictures.Near()), ("Assets/Tree.png", SceneryPictures.Tree()), ("Assets/Bush.png", SceneryPictures.Bush()),
        ("template.png", Preview()),
        .. PlatformerSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
    ];

    /// <summary>The picture of the sample in the list of them: the runner jumps over a piece of the ground for a coin.</summary>
    private static byte[] Preview()
    {
        const int Side = 128;
        var canvas = new Canvas(Side, Side);
        var cell = canvas.In(0, 0, Side, Side, 0, 0);
        GroundPictures.Island(cell.Moved(6, 88).Sized(0.605f, 0.4f));
        ThingPictures.Coin(cell.Moved(106, 27).Sized(0.62f), turn: 0.45f);
        BeingPictures.Jumping(cell.Moved(52, 84).Sized(0.68f));
        return canvas.ToPng();
    }
}
