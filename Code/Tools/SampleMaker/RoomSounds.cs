// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker;

/// <summary>What is heard in the starter "room": shoes on boards, a door, a switch, a crate and the air outside.</summary>
internal static class RoomSounds
{
    private const int Steps = 4;

    public static IEnumerable<(string Name, Sound Sound)> All()
    {
        for (var number = 1; number <= Steps; number++) yield return ($"Step{number}", Step(number));
        yield return ("DoorMoves", new Sound(1.1f, seed: 20)
            .Knock(0, 0.7f, 2300, 0.006f, ring: 3).Knock(0.045f, 0.5f, 1500, 0.01f, ring: 3)
            .Creak(0.1f, 0.95f, 5, through => 46 + 60 * through * (1 - through) * 4 + 12 * MathF.Sin(9 * through), 430, 910, 1720).Finish(0.5f));
        yield return ("DoorShuts", new Sound(0.5f, seed: 21)
            .Thump(0, 1, 130, 62, 0.07f).Knock(0, 1.6f, 320, 0.035f).Knock(0.012f, 0.6f, 2100, 0.007f, ring: 4).Knock(0.05f, 0.35f, 1650, 0.008f, ring: 4).Finish(0.8f));
        yield return ("Switch", new Sound(0.12f, seed: 22)
            .Knock(0, 1, 3100, 0.0025f, ring: 4).Knock(0.018f, 0.8f, 1900, 0.004f, ring: 5).Knock(0.018f, 0.5f, 420, 0.012f).Finish(0.55f));
        yield return ("CrateLands", new Sound(0.35f, seed: 23)
            .Thump(0, 0.8f, 170, 95, 0.045f).Knock(0, 1.4f, 540, 0.03f, ring: 2).Knock(0.05f, 0.6f, 700, 0.025f, ring: 2).Finish(0.75f));
        yield return ("Air", new Sound(4, seed: 24).Wind(1, 240).Wind(0.3f, 700).Finish(0.3f, fadeOut: 0));
    }

    /// <summary>The heel and then the toe on a board, each time another board.</summary>
    private static Sound Step(int number)
    {
        const float HeelToToe = 0.075f;
        var board = 1 + 0.09f * (number - (Steps + 1) / 2f);
        return new Sound(0.28f, seed: number)
            .Thump(0, 0.9f, 150 * board, 74 * board, 0.035f).Knock(0, 1.1f, 420 * board, 0.02f, ring: 1.5f).Knock(0, 0.25f, 2600, 0.006f)
            .Thump(HeelToToe, 0.35f, 180 * board, 100 * board, 0.025f).Knock(HeelToToe, 0.7f, 760 * board, 0.018f, ring: 1.5f).Knock(HeelToToe, 0.2f, 3200, 0.012f).Finish(0.6f);
    }
}
