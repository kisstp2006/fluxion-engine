// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Showcase;

/// <summary>What the shader showcase has that is made by code.</summary>
internal static class ShowcaseFiles
{
    public static IEnumerable<(string File, byte[] Bytes)> All() =>
    [
        .. Pictures.All().Concat(Models.All()).Select(each => ($"Assets/{each.File}", each.Bytes)),
        .. ShowcaseSounds.All().Select(each => ($"Assets/Sounds/{each.Name}.wav", each.Sound.ToWav())),
        ("template.png", Pictures.Preview()),
    ];
}
