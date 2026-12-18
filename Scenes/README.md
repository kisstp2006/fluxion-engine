# Scenes

Two large models to look round, on the monitor or in a headset. The
repository does not carry them: each `.bat` here downloads one beside
itself, where Git ignores it, and the sample of the same name reads it
from there.

| Model | Download | Sample |
| --- | --- | --- |
| Crytek Sponza, about 50 MB | `download-sponza.bat` puts it in `Sponza\` | `Code/Samples/Sponza` |
| Amazon Lumberyard Bistro, about 850 MB zipped, 1.7 GB unpacked | `download-bistro.bat` puts it in `Bistro\` | `Code/Samples/Bistro` |

Each `.bat` needs only what Windows 10 brings, `curl.exe` and `tar.exe`,
and Git for Sponza. It does nothing when its model is already there, and
exits with code 1 and says why when the download fails.

- **Sponza** is a sparse, blob-less clone of
  [KhronosGroup/glTF-Sample-Assets](https://github.com/KhronosGroup/glTF-Sample-Assets)
  that fetches only `Models/Sponza`.
- **Bistro** is `Bistro_v5_2.zip` from
  [NVIDIA ORCA](https://developer.nvidia.com/orca/amazon-lumberyard-bistro),
  through `https://developer.nvidia.com/downloads/bistro`, which hands out
  a signed link that expires. A zip already saved is unpacked instead:
  the one given as the argument, `download-bistro.bat D:\Bistro_v5_2.zip`,
  or `Bistro_v5_2.zip` in the Downloads folder, for which a fresh one is
  downloaded if it does not unpack. If the link stops leading to the zip
  without a browser, the `.bat` opens the page in the browser, and once
  the zip is saved there, running it again unpacks it.

## The samples

```bash
dotnet run --project Code/Samples/Sponza -c Release
dotnet run --project Code/Samples/Bistro -c Release
```

Each reads its model at run time and lights it as the renderer's
benchmarks do: the sun with its shadow, the sky, the light from
everywhere and AgX. `FLUXION_SPONZA` (the glTF or its folder) and
`FLUXION_BISTRO` (the folder Bistro was unpacked to) name a model kept
elsewhere, as for the renderer's tests; one that names no model is said
and passed over for the download here. Without its model a sample says
which `.bat` to run and exits with code 2.

- **On the monitor:** hold the right mouse button to look round. WASD
  moves, Q and E go down and up, and Shift is faster.
- **In a headset:** with an OpenXR runtime and a headset, the world shows
  in the headset, seated, and the monitor mirrors the left eye. The same
  keys move you, the right mouse button turns you, and R recentres the
  view on the headset.

Escape leaves. They draw with Direct3D 12 unless `--backend` says
otherwise.

## Licences

- **Crytek Sponza**, © 2016 Crytek, under the
  [CRYENGINE Limited License Agreement](https://www.cryengine.com/ce-terms),
  as the `LICENSE.md` of its glTF in
  [KhronosGroup/glTF-Sample-Assets](https://github.com/KhronosGroup/glTF-Sample-Assets/tree/main/Models/Sponza)
  gives it. Frank Meinl made this Sponza for Crytek in 2010, after Marko
  Dabrovic's of 2002.
- **Amazon Lumberyard Bistro**, by Amazon Lumberyard (2017), under the
  [Creative Commons Attribution 4.0](https://creativecommons.org/licenses/by/4.0/)
  licence (CC BY 4.0), from the
  [NVIDIA Open Research Content Archive (ORCA)](https://developer.nvidia.com/orca/amazon-lumberyard-bistro).

Each download keeps the licence it came with beside the model.
