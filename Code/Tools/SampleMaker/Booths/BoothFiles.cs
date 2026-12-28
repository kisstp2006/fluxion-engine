// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Booths;

/// <summary>What the tour of light has that is made by code.</summary>
internal static class BoothFiles
{
    public static IEnumerable<(string File, byte[] Bytes)> All() =>
        SetPictures.All().Select(each => ($"Assets/Pictures/{each.Name}.png", each.Picture())).Append(("template.png", Sign.Preview()))
            .Concat(HouseForms.All().Concat(LampForms.All()).Concat(SurfaceForms.All()).Concat(LensForms.All()).Select(each => ($"Assets/Forms/{each.Name}.glb", each.Form().ToGlb(each.Name))));
}
