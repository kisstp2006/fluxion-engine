// SPDX-License-Identifier: MIT OR Apache-2.0
// Amazon Lumberyard Bistro's street to look round, on the monitor or in a headset. Scenes\download-bistro.bat in the
// repository downloads it, or FLUXION_BISTRO names the folder it was unpacked to, as for the renderer's tests.
using System.Numerics;
using Fluxion.Samples.Viewer;

return ModelViewer.Run(args, new ViewedModel
{
    Name = "Bistro", Script = "download-bistro.bat", Variable = "FLUXION_BISTRO", DownloadFolder = "Bistro", FileName = "BistroExterior.fbx",
    // In the street beside the cafe, at a person's eyes, looking up the street, under the benchmarks' high sun.
    Eyes = new Vector3(-4.6f, 2.9f, 17.3f), LookingAt = new Vector3(-15.8f, 3.2f, -15.2f), SunWay = new Vector3(0.3f, -1, 0.5f),
});
