{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Pusher",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Pusher", "About": "The figure goes where it is told, and nothing pushes it. Have it bring a crate onto each of the plates.", "Source": "Game/Pusher.cs walks it with MoveAndSlide, and gives what it runs into a speed. Set its Push to 0.2 in scenes/stands/pusher.json, and the crates are heavy.", "Distance": 7, "Middle": 0.06 },
        { "type": "{{Namespace}}.Experiment", "Does": "", "Steers": "Walk" }
      ]
    },
    {
      "uuid": "60ae3daa-278a-48e2-a285-9142dff0c42e",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "a0972faa-5c38-4b5c-aca4-b128dbef3f54",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Pusher.png}}", "size": { "x": 2.23077, "y": 2.23077, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "2e89f61c-5772-42f5-8cc8-732005c5b7c6",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Kerbs",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.32 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Kerbs.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "d2562fb7-39c8-4ccc-8c8c-bd29b38e1a88",
      "parent": "2e89f61c-5772-42f5-8cc8-732005c5b7c6",
      "name": "Behind",
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": -2.1 } },
      "Collider3D": { "extents": { "x": 2.85, "y": 0.11, "z": 0.045 } }
    },
    {
      "uuid": "438f8880-4762-4818-a3e0-482e07caa88a",
      "parent": "2e89f61c-5772-42f5-8cc8-732005c5b7c6",
      "name": "On the left",
      "Transform3D": { "position": { "x": -2.85, "y": 0.11, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.11, "z": 2.1 } }
    },
    {
      "uuid": "9999a20d-5744-4a3e-a7ff-4d2229c2f3b7",
      "parent": "2e89f61c-5772-42f5-8cc8-732005c5b7c6",
      "name": "In front",
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": 2.1 } },
      "Collider3D": { "extents": { "x": 2.85, "y": 0.11, "z": 0.045 } }
    },
    {
      "uuid": "115cf642-7457-4dd8-8d95-8ece6f1b27be",
      "parent": "2e89f61c-5772-42f5-8cc8-732005c5b7c6",
      "name": "On the right",
      "Transform3D": { "position": { "x": 2.85, "y": 0.11, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.11, "z": 2.1 } }
    },
    {
      "uuid": "809c894d-ed67-47c0-b3e3-945e1e584210",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Peg",
      "Transform3D": { "position": { "x": -1.9, "y": 0.02, "z": 0.85 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "CharacterBody3D": { "max_step_height": 0.05 },
      "Collider3D": { "shape": "capsule", "radius": 0.2, "height": 0.93, "offset": { "x": 0, "y": 0.465, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Pusher", "Figure": "d451da6a-ebc1-4a99-a654-b5d37c88b404" } ]
    },
    {
      "uuid": "d451da6a-ebc1-4a99-a654-b5d37c88b404",
      "parent": "809c894d-ed67-47c0-b3e3-945e1e584210",
      "name": "Figure",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Peg.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Ink", "material": "{{Asset:Assets/Materials/Ink.mat3d}}" } ] }
    },
    {
      "uuid": "114c2f5c-bc37-4256-a2b3-7cb8f9199a06",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Crate 1",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": -0.35, "y": 0.3, "z": 0.85 }, "rotation": { "x": 0, "y": 0.04998, "z": 0, "w": 0.99875 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "e6515588-691d-48e4-beb5-d1b8b43c96d3",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Crate 2",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": 0.4, "y": 0.3, "z": -0.35 }, "rotation": { "x": 0, "y": -0.03999, "z": 0, "w": 0.9992 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "54efeb87-3d0a-4581-97cd-7e7c96fc5dbf",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Crate 3",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": -0.7, "y": 0.3, "z": -1.35 }, "rotation": { "x": 0, "y": 0.09983, "z": 0, "w": 0.995 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "729a491d-d974-473b-bbcf-64a6465b335e",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Plates",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Counts", "All": 3 } ],
      "connections": [
        { "on": "Counts.Complete", "to": "e5e3914d-0d2a-43b9-b204-fe013e96a08d", "call": "AudioPlayer.Play" },
        { "on": "Counts.Complete", "to": "ffd59df5-cbf1-4ea2-9bda-fbf6d81a16a3", "call": "{{Namespace}}.Slides.Open" },
        { "on": "Counts.Missing", "to": "ffd59df5-cbf1-4ea2-9bda-fbf6d81a16a3", "call": "{{Namespace}}.Slides.Close" }
      ]
    },
    {
      "uuid": "67394e0c-2324-4584-b9f6-28aca4f373de",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Plate 1",
      "Transform3D": { "position": { "x": 1.75, "y": 0, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Plate for crates.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "Area3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 0.2, "height": 0.3, "offset": { "x": 0, "y": 0.2, "z": 0 }, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "scripts": [ { "type": "{{Namespace}}.Plate", "Shine": "942e0ee9-8b4d-4e59-9fd6-0fd0a6aabdf6" } ],
      "connections": [
        { "on": "Plate.Pressed", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.Add" },
        { "on": "Plate.Pressed", "to": "3dd9a01d-bf53-48c3-9aff-7d1d05e78354", "call": "AudioPlayer.Play" },
        { "on": "Plate.Released", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.TakeAway" }
      ]
    },
    {
      "uuid": "3dd9a01d-bf53-48c3-9aff-7d1d05e78354",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Lamp 1",
      "Transform3D": { "position": { "x": 2.48, "y": 0, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lamp.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Lamp.wav}}", "volume_db": -8, "pitch": 1 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "2a7b7d4e-ff01-4fb8-8d25-7c63364fd5ea",
      "parent": "3dd9a01d-bf53-48c3-9aff-7d1d05e78354",
      "name": "Bulb",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "942e0ee9-8b4d-4e59-9fd6-0fd0a6aabdf6",
      "parent": "3dd9a01d-bf53-48c3-9aff-7d1d05e78354",
      "name": "Shine",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 }, "scale": { "x": 1.06, "y": 1.06, "z": 1.06 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Lamp on.mat3d}}" } ] },
      "PointLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.4, "a": 1 }, "intensity": 60000, "range": 3, "radius": 0.13 }
    },
    {
      "uuid": "f7b08acc-8d8d-4e91-946b-9e15387b99a1",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Plate 2",
      "Transform3D": { "position": { "x": 1.75, "y": 0, "z": -0.35 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Plate for crates.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "Area3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 0.2, "height": 0.3, "offset": { "x": 0, "y": 0.2, "z": 0 }, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "scripts": [ { "type": "{{Namespace}}.Plate", "Shine": "5a5eadc7-4f40-4433-8b5c-e6384d769983" } ],
      "connections": [
        { "on": "Plate.Pressed", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.Add" },
        { "on": "Plate.Pressed", "to": "98b34999-e564-4dc2-8f10-41a84e22a160", "call": "AudioPlayer.Play" },
        { "on": "Plate.Released", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.TakeAway" }
      ]
    },
    {
      "uuid": "98b34999-e564-4dc2-8f10-41a84e22a160",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Lamp 2",
      "Transform3D": { "position": { "x": 2.48, "y": 0, "z": -0.35 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lamp.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Lamp.wav}}", "volume_db": -8, "pitch": 1.25 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "01559e0a-9317-452f-a1c6-578b8efc3b05",
      "parent": "98b34999-e564-4dc2-8f10-41a84e22a160",
      "name": "Bulb",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "5a5eadc7-4f40-4433-8b5c-e6384d769983",
      "parent": "98b34999-e564-4dc2-8f10-41a84e22a160",
      "name": "Shine",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 }, "scale": { "x": 1.06, "y": 1.06, "z": 1.06 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Lamp on.mat3d}}" } ] },
      "PointLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.4, "a": 1 }, "intensity": 60000, "range": 3, "radius": 0.13 }
    },
    {
      "uuid": "9321b5a7-06bf-4666-9e97-a936894df29d",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Plate 3",
      "Transform3D": { "position": { "x": 1.75, "y": 0, "z": -1.55 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Plate for crates.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "Area3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 0.2, "height": 0.3, "offset": { "x": 0, "y": 0.2, "z": 0 }, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "scripts": [ { "type": "{{Namespace}}.Plate", "Shine": "f58bdad6-f084-4733-a960-ecb8cf90322f" } ],
      "connections": [
        { "on": "Plate.Pressed", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.Add" },
        { "on": "Plate.Pressed", "to": "09036dd5-6068-4d21-b3f7-2cadc5282c75", "call": "AudioPlayer.Play" },
        { "on": "Plate.Released", "to": "729a491d-d974-473b-bbcf-64a6465b335e", "call": "{{Namespace}}.Counts.TakeAway" }
      ]
    },
    {
      "uuid": "09036dd5-6068-4d21-b3f7-2cadc5282c75",
      "parent": "729a491d-d974-473b-bbcf-64a6465b335e",
      "name": "Lamp 3",
      "Transform3D": { "position": { "x": 2.48, "y": 0, "z": -1.55 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lamp.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Lamp.wav}}", "volume_db": -8, "pitch": 1.5 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "2b576ba3-fd13-4aa0-a097-378fbe74a622",
      "parent": "09036dd5-6068-4d21-b3f7-2cadc5282c75",
      "name": "Bulb",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "f58bdad6-f084-4733-a960-ecb8cf90322f",
      "parent": "09036dd5-6068-4d21-b3f7-2cadc5282c75",
      "name": "Shine",
      "Transform3D": { "position": { "x": 0, "y": 0.99, "z": 0 }, "scale": { "x": 1.06, "y": 1.06, "z": 1.06 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bulb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Lamp on.mat3d}}" } ] },
      "PointLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.4, "a": 1 }, "intensity": 60000, "range": 3, "radius": 0.13 }
    },
    {
      "uuid": "d1eed8aa-ee69-45e4-abad-bb65b558d391",
      "parent": "62b37830-f32c-4231-ae42-cbb2bb5bd445",
      "name": "Flag pole",
      "Transform3D": { "position": { "x": -2.45, "y": 0, "z": -2 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flag pole.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "ffd59df5-cbf1-4ea2-9bda-fbf6d81a16a3",
      "parent": "d1eed8aa-ee69-45e4-abad-bb65b558d391",
      "name": "Flag",
      "Transform3D": { "position": { "x": 0, "y": 0.15, "z": 0 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flag.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Slides", "Way": [0, 1.1, 0], "Takes": 1.2 } ]
    },
    {
      "uuid": "e5e3914d-0d2a-43b9-b204-fe013e96a08d",
      "parent": "d1eed8aa-ee69-45e4-abad-bb65b558d391",
      "name": "All lit",
      "Transform3D": { "position": { "x": 0, "y": 1, "z": 0 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/All done.wav}}", "volume_db": -4 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
