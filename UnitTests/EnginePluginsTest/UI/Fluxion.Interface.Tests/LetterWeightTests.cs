// SPDX-License-Identifier: MIT OR Apache-2.0
// Words drawn heavier: their edges stand out more, and nothing else is another.
using Fluxion.Plugins.UI;

internal static class LetterWeightTests
{
    public static void Run(TestApp application)
    {
        var renderer = application.Plugins.Service<UserInterface>().Renderer!;
        byte[] Shown(float weight)
        {
            renderer.LetterWeight = weight;
            application.RunFrame();
            return application.Graphics!.ReadPixels();
        }
        var plain = Shown(1);
        var heavy = Shown(1.4f);
        var changed = Enumerable.Range(0, plain.Length).Where(at => plain[at] != heavy[at]).ToArray();
        Check.That(changed.Length > 100, $"a letter's edges stand out more ({changed.Length} values)");
        // A pixel that no letter covers, or that one covers whole, is as it was: as many are the ground's colour as before.
        static int MostSeen(byte[] pixels) => pixels.Chunk(4).GroupBy(pixel => BitConverter.ToUInt32(pixel)).Max(group => group.Count());
        Check.That(MostSeen(plain) == MostSeen(heavy), "and they take no more room");
        Check.That(Shown(1).AsSpan().SequenceEqual(plain), "and back they are as they were");
    }
}
