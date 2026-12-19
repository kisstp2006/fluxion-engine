// SPDX-License-Identifier: MIT OR Apache-2.0
// Crytek Sponza to look round, on the monitor or in a headset. Scenes\download-sponza.bat in the repository downloads
// it, or FLUXION_SPONZA names its glTF, as for the renderer's tests.
using System.Numerics;
using Fluxion.Samples.Viewer;

return ModelViewer.Run(args, new ViewedModel
{
    Name = "Sponza", Script = "download-sponza.bat", Variable = "FLUXION_SPONZA", DownloadFolder = Path.Combine("Sponza", "glTF"), FileName = "Sponza.gltf",
    // At the west end of the court, at a person's eyes, looking along it, under a high sun: where the benchmarks stand.
    Eyes = new Vector3(-9, 1.7f, 0), LookingAt = new Vector3(9, 3, 0), SunWay = new Vector3(0.25f, -1, 0.15f),
});
