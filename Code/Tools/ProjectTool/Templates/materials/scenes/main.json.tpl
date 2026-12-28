{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "4be15942-cae8-46d0-becc-d5ce1869a552",
      "name": "Studio",
      "Environment": { "ambient_intensity": 1, "tonemap": "agx", "glow": true, "glow_intensity": 0.06 },
      "World3D": {},
      "SkyPicture3D": { "picture": "{{Asset:Assets/Studio.hdr}}", "luminance": 1100, "tint": { "r": 1, "g": 0.95, "b": 0.87, "a": 1 }, "turn": 2.4 }
    },
    {
      "uuid": "a901a0d0-3016-483d-a9d2-216d5a47f001",
      "name": "Lamp",
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.95, "b": 0.88, "a": 1 }, "illuminance": 2600, "angular_size": 0.09 },
      "Shadow3D": { "max_distance": 60 },
      "Transform3D": { "position": { "x": -7, "y": 9, "z": 6 }, "rotation": { "x": -0.31327, "y": -0.42802, "z": -0.16111, "w": 0.83229 } }
    },
    {
      "uuid": "c02827f2-8141-4ee8-b187-75366e53d07a",
      "name": "Camera",
      "Camera3D": { "field_of_view": 0.68, "far": 80, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 9.6, "local": false },
      "Transform3D": { "position": { "x": 0, "y": 6.7, "z": 9.4 }, "rotation": { "x": -0.23527, "y": 0.00000, "z": 0.00000, "w": 0.97193 } },
      "scripts": [ { "type": "{{Namespace}}.TourCamera", "Stands": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb", "First": "e1a80413-950f-4f94-ba1a-2de16aec6477", "Title": "251336d5-797b-485a-bdb3-7c25abf573d7", "About": "e178aa05-1897-4674-998d-2d0f6c9014c1", "Source": "26e99844-f0c9-4b4f-a9c4-2b8bebc18a2f", "Overview": "Material Gallery" } ]
    },
    {
      "uuid": "bec0a769-0623-4ca2-87dd-f2595de75403",
      "name": "Floor",
      "Material3D": { "material": "{{Asset:Assets/Floor.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 60, "y": 1, "z": 60 } },
      "Transform3D": {}
    },
    {
      "uuid": "068d8bd1-3ac3-4173-8179-8fc278cbde4e",
      "name": "Wall",
      "Material3D": { "material": "{{Asset:Assets/Wall.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 40, "y": 14, "z": 0.2 } },
      "Transform3D": { "position": { "x": 0, "y": 7, "z": -8 } }
    },
    {
      "uuid": "4788664e-733b-4f02-872f-8274e0031d04",
      "name": "Wall lamp 1",
      "SpotLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.55, "a": 1 }, "intensity": 42000, "range": 9, "radius": 0.05, "angle": 0.75, "blend": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -5.4, "y": 5.4, "z": -7 }, "rotation": { "x": -0.60519, "y": 0.00000, "z": 0.00000, "w": 0.79608 } }
    },
    {
      "uuid": "488867e1-cf0a-409d-a5e3-84dca41ca150",
      "name": "Wall lamp 2",
      "SpotLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.55, "a": 1 }, "intensity": 42000, "range": 9, "radius": 0.05, "angle": 0.75, "blend": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -2.7, "y": 5.4, "z": -7 }, "rotation": { "x": -0.60519, "y": 0.00000, "z": 0.00000, "w": 0.79608 } }
    },
    {
      "uuid": "45886328-2adc-4a28-a598-ec007465b4e0",
      "name": "Wall lamp 3",
      "SpotLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.55, "a": 1 }, "intensity": 42000, "range": 9, "radius": 0.05, "angle": 0.75, "blend": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 5.4, "z": -7 }, "rotation": { "x": -0.60519, "y": 0.00000, "z": 0.00000, "w": 0.79608 } }
    },
    {
      "uuid": "468864bb-86ae-4c43-844c-0ee831cdb114",
      "name": "Wall lamp 4",
      "SpotLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.55, "a": 1 }, "intensity": 42000, "range": 9, "radius": 0.05, "angle": 0.75, "blend": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 2.7, "y": 5.4, "z": -7 }, "rotation": { "x": -0.60519, "y": 0.00000, "z": 0.00000, "w": 0.79608 } }
    },
    {
      "uuid": "4b886c9a-e280-45de-8201-dc84f712258c",
      "name": "Wall lamp 5",
      "SpotLight3D": { "color": { "r": 1, "g": 0.78, "b": 0.55, "a": 1 }, "intensity": 42000, "range": 9, "radius": 0.05, "angle": 0.75, "blend": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 5.4, "y": 5.4, "z": -7 }, "rotation": { "x": -0.60519, "y": 0.00000, "z": 0.00000, "w": 0.79608 } }
    },
    {
      "uuid": "f1bcc6e9-c37f-4d1c-8256-c353b0c8c3e5",
      "name": "Step 1",
      "Material3D": { "material": "{{Asset:Assets/Plinth.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.25, "y": 0.55, "z": 6.8 } },
      "Transform3D": { "position": { "x": 0, "y": 0.275, "z": -2.55 } }
    },
    {
      "uuid": "f0bcc556-1f4d-44b1-918a-6a1b7688e8c3",
      "name": "Step 2",
      "Material3D": { "material": "{{Asset:Assets/Plinth.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.25, "y": 0.8, "z": 5.1 } },
      "Transform3D": { "position": { "x": 0, "y": 0.95, "z": -3.4 } }
    },
    {
      "uuid": "efbcc3c3-7b1b-42ca-a0bd-a76724b6d4f1",
      "name": "Step 3",
      "Material3D": { "material": "{{Asset:Assets/Plinth.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.25, "y": 0.8, "z": 3.4 } },
      "Transform3D": { "position": { "x": 0, "y": 1.75, "z": -4.25 } }
    },
    {
      "uuid": "eebcc230-d6e9-485f-aff1-6c2fe172578b",
      "name": "Step 4",
      "Material3D": { "material": "{{Asset:Assets/Plinth.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.25, "y": 0.8, "z": 1.7 } },
      "Transform3D": { "position": { "x": 0, "y": 2.55, "z": -5.1 } }
    },
    {
      "uuid": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Stands",
      "Transform3D": {}
    },
    {
      "uuid": "e1a80413-950f-4f94-ba1a-2de16aec6477",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Gold",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -3.1, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Gold", "About": "A metal: its colour is what it throws back", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "088ec64f-d0e5-5d79-af5d-a8f1be493011", "path": "Plaque", "Label3D": { "text": "Gold" } } ]
    },
    {
      "uuid": "d1a04fc9-5290-45d6-ad3e-3f2d3f45e827",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Car paint",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -1.55, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Car paint.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Car paint", "About": "Flakes of metal below a clear coat", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "8054b718-01e1-537f-8f2e-fa719d2d411b", "path": "Plaque", "Label3D": { "text": "Car paint" } } ]
    },
    {
      "uuid": "fb0672eb-d264-434a-8e0b-bdbf9394fb59",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Velvet",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Velvet.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Velvet", "About": "A fuzz that catches the light at its edge", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "ed1a2f57-6ed8-54b1-8482-a7a5fbe3dea3", "path": "Plaque", "Label3D": { "text": "Velvet" } } ]
    },
    {
      "uuid": "413891d0-aa42-42c7-a407-9af7da958713",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Black pearl",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 1.55, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Black pearl.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Black pearl", "About": "A film as thin as light is long: its colours turn with the way one looks", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "d29983fb-a892-5a50-b43d-7c68c1be2c62", "path": "Plaque", "Label3D": { "text": "Black pearl" } } ]
    },
    {
      "uuid": "158399ef-ce90-4767-9a60-6b58cf6f480c",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Jade",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 3.1, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Jade.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Jade", "About": "Light goes under its surface and comes out beside it", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "f286e779-b0ce-572c-ae9f-a40fe58727b0", "path": "Plaque", "Label3D": { "text": "Jade" } } ]
    },
    {
      "uuid": "644ebe00-b0d7-4a5c-b598-8c5ceb68414c",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Marble",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -3.1, "y": 1.35, "z": -1.7 } },
      "Material3D": { "material": "{{Asset:Assets/Marble.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Marble", "About": "Stripes torn by clouds, their crests sharpened to veins", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "758301e4-4517-5dfa-a558-a8b256079fef", "path": "Plaque", "Label3D": { "text": "Marble" } } ]
    },
    {
      "uuid": "1493bff2-55cd-4b94-b4ec-f9e2722fa396",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Oak",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -1.55, "y": 1.35, "z": -1.7 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Oak", "About": "Rings round the heart of a trunk, and fibres along it", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "21b382f8-8669-58ce-88a0-bf5ad033b3ac", "path": "Plaque", "Label3D": { "text": "Oak" } } ]
    },
    {
      "uuid": "e2fc0f8b-015d-4de0-9f78-6fb5d0798eeb",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Bricks",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0, "y": 1.35, "z": -1.7 } },
      "Material3D": { "material": "{{Asset:Assets/Bricks.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Bricks", "About": "Each brick has a colour of its own, and the mortar lies deeper", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "1d5cdaf9-ba88-50f1-9272-8b51b51a3847", "path": "Plaque", "Label3D": { "text": "Bricks" } } ]
    },
    {
      "uuid": "85b2fbe2-b4b5-4515-b958-35739bf1d7eb",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Rusty paint",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 1.55, "y": 1.35, "z": -1.7 } },
      "Material3D": { "material": "{{Asset:Assets/Rusty paint.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Rusty paint", "About": "One noise takes off the paint and eats the metal below", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "7a78ef40-7abe-5dcb-87b4-44b52a23e92d", "path": "Plaque", "Label3D": { "text": "Rusty paint" } } ]
    },
    {
      "uuid": "1c2af6c7-98b1-49f4-8079-5c0d0d8c5683",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Mossy stone",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 3.1, "y": 1.35, "z": -1.7 } },
      "Material3D": { "material": "{{Asset:Assets/Mossy stone.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Mossy stone", "About": "Moss grows on what faces up", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "bc6581ea-f7ef-5720-a9ae-f55027d59583", "path": "Plaque", "Label3D": { "text": "Mossy stone" } } ]
    },
    {
      "uuid": "879cb6ab-c897-4576-8d24-442b7a44dca5",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Glass",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -3.1, "y": 2.15, "z": -3.4 } },
      "Material3D": { "material": "{{Asset:Assets/Glass.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Glass", "About": "Bends what is behind it, in waves as old glass does", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "61e13b23-c5d6-5033-9e62-2ccc8f635994", "path": "Plaque", "Label3D": { "text": "Glass" } } ]
    },
    {
      "uuid": "70165cdb-76b6-474a-825a-45cf58595169",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Lava",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -1.55, "y": 2.15, "z": -3.4 } },
      "Material3D": { "material": "{{Asset:Assets/Lava.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Lava", "About": "Glows between its pieces, by its heat in kelvins", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "37313869-a330-5797-b110-953ad3ac72ae", "path": "Plaque", "Label3D": { "text": "Lava" } } ]
    },
    {
      "uuid": "10e48bc2-0766-427c-84c4-befa0138e02e",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Hologram",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0, "y": 2.15, "z": -3.4 } },
      "Material3D": { "material": "{{Asset:Assets/Hologram.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Hologram", "About": "Drawn as it is, without light: lines that climb", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "ea6cf77a-dacf-5571-8e4a-5f5cd9cbaa89", "path": "Plaque", "Label3D": { "text": "Hologram" } } ]
    },
    {
      "uuid": "5e76461d-1ce2-48e9-a34d-966c72dbdfb0",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Enamel",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 1.55, "y": 2.15, "z": -3.4 } },
      "Material3D": { "material": "{{Asset:Assets/Enamel.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Enamel", "About": "Colours folded into each other below a clear coat", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "7de1d0f6-14ba-5df5-ac79-22d9b679f197", "path": "Plaque", "Label3D": { "text": "Enamel" } } ]
    },
    {
      "uuid": "a8a75d0c-8b24-4939-bdda-5dadb490f831",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Dry mud",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 3.1, "y": 2.15, "z": -3.4 } },
      "Material3D": { "material": "{{Asset:Assets/Dry mud.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Dry mud", "About": "Cells, and how far it is to their edge", "Source": "Its pattern is ported from Blender's Cycles, Copyright 2011-2022 Blender Foundation, Apache License 2.0" } ],
      "changes": [ { "uuid": "72379a69-e144-5b6f-b692-474afb23ed44", "path": "Plaque", "Label3D": { "text": "Dry mud" } } ]
    },
    {
      "uuid": "0c951fbb-070e-4b1a-a347-d2bf09bf5579",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Jelly",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -3.1, "y": 2.95, "z": -5.1 } },
      "Material3D": { "material": "{{Asset:Assets/Jelly.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Jelly", "About": "A shader by hand that moves the corners", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "fe993560-103e-5250-b462-ae1ea42f2761", "path": "Plaque", "Label3D": { "text": "Jelly" } } ]
    },
    {
      "uuid": "b97d8535-40b0-4533-adb8-b69ee0f8156a",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Brushed steel",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -1.55, "y": 2.95, "z": -5.1 } },
      "Material3D": { "material": "{{Asset:Assets/Brushed steel.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Brushed steel", "About": "Its shine is drawn long across the brush", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "0a3e07cd-6850-5292-a53e-59a192aa5114", "path": "Plaque", "Label3D": { "text": "Brushed steel" } } ]
    },
    {
      "uuid": "4abf8a0d-606d-4982-9b67-0115a57415c7",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Dissolving",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0, "y": 2.95, "z": -5.1 } },
      "Material3D": { "material": "{{Asset:Assets/Dissolving.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Dissolving", "About": "A shader by hand that cuts holes with a glowing edge", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "8e2abc58-0963-5b90-bd17-44cb17c94a22", "path": "Plaque", "Label3D": { "text": "Dissolving" } } ]
    },
    {
      "uuid": "48b63e6d-d4d5-4700-a8b9-16338a6abd6d",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Toon",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 1.55, "y": 2.95, "z": -5.1 } },
      "Material3D": { "material": "{{Asset:Assets/Toon.mat3d}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Toon", "About": "Light in two steps, a colour for the shade and an outline", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "5e24b2e0-36a4-5327-84df-50792c223502", "path": "Plaque", "Label3D": { "text": "Toon" } } ]
    },
    {
      "uuid": "abd09808-3312-484d-8055-e145ca7bfb29",
      "parent": "6aac7b9c-9fb8-4a9b-a2a6-227f7f3253fb",
      "name": "Print",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 3.1, "y": 2.95, "z": -5.1 } },
      "Material3D": { "material": "{{Asset:Assets/Print.mtlx}}" },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Print", "About": "Nodes say the colour of the shade: dots of ink", "Source": "Made for this gallery" } ],
      "changes": [ { "uuid": "93ff99b7-c44c-5ab0-be01-8cae84dafee3", "path": "Plaque", "Label3D": { "text": "Print" } } ]
    },
    {
      "uuid": "3aa9565d-6852-4514-a0b4-9a5729760db9",
      "name": "Screen",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "CanvasLayer": {},
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    },
    {
      "uuid": "251336d5-797b-485a-bdb3-7c25abf573d7",
      "parent": "3aa9565d-6852-4514-a0b4-9a5729760db9",
      "name": "Title",
      "Control": { "position": "anchored", "anchor_top": 0.835, "anchor_right": 1, "anchor_bottom": 0.885, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center", "outline_width": 3, "outline_color": { "r": 0, "g": 0, "b": 0, "a": 0.6 } },
      "ThemeOverride": { "override_font_size": true, "font_size": 26, "override_font_color": true, "font_color": { "r": 1, "g": 0.98, "b": 0.94, "a": 1 } }
    },
    {
      "uuid": "e178aa05-1897-4674-998d-2d0f6c9014c1",
      "parent": "3aa9565d-6852-4514-a0b4-9a5729760db9",
      "name": "Made of",
      "Control": { "position": "anchored", "anchor_top": 0.885, "anchor_right": 1, "anchor_bottom": 0.925, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center", "outline_width": 3, "outline_color": { "r": 0, "g": 0, "b": 0, "a": 0.6 } },
      "ThemeOverride": { "override_font_size": true, "font_size": 16, "override_font_color": true, "font_color": { "r": 0.86, "g": 0.85, "b": 0.82, "a": 1 } }
    },
    {
      "uuid": "26e99844-f0c9-4b4f-a9c4-2b8bebc18a2f",
      "parent": "3aa9565d-6852-4514-a0b4-9a5729760db9",
      "name": "Source",
      "Control": { "position": "anchored", "anchor_top": 0.925, "anchor_right": 1, "anchor_bottom": 0.96, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center", "outline_width": 3, "outline_color": { "r": 0, "g": 0, "b": 0, "a": 0.6 } },
      "ThemeOverride": { "override_font_size": true, "font_size": 13, "override_font_color": true, "font_color": { "r": 0.62, "g": 0.61, "b": 0.6, "a": 1 } }
    }
  ]
}
