{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "c016868b-23d8-48a0-a4a2-ebbe793160c8",
      "name": "Night falls",
      "scripts": [ { "type": "{{Namespace}}.PlayAgain" } ],
      "TimelinePlayer": { "timeline": "{{Asset:Assets/NightFalls.timeline}}", "autoplay": true }
    },
    {
      "uuid": "82bd36d1-a821-46da-aa2a-2eaf6d31e104",
      "name": "Camera",
      "AudioListener3D": {},
      "Camera3D": { "field_of_view": 0.7, "far": 100, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 9, "local": false },
      "Transform3D": { "position": { "x": 2.3, "y": 1.7, "z": 6.4 }, "rotation": { "x": -0.0318, "y": 0.1667, "z": 0.0054, "w": 0.9855 } }
    },
    {
      "uuid": "3f7cae52-fcd6-4dd7-b7bf-27da72b21bf6",
      "name": "Sky",
      "Environment": { "ambient_color": { "r": 0.7, "g": 0.8, "b": 1, "a": 1 }, "ambient_intensity": 180, "tonemap": "neutral", "glow": true },
      "World3D": { "background": { "x": 0.36, "y": 0.56, "z": 0.72, "w": 1 } }
    },
    {
      "uuid": "d2b80425-23ed-4a61-aa7e-8249316658b1",
      "name": "Sun",
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.94, "b": 0.85, "a": 1 }, "illuminance": 1600 },
      "Shadow3D": { "max_distance": 40 },
      "Transform3D": { "position": { "x": 5, "y": 5, "z": 4 }, "rotation": { "x": -0.2725, "y": 0.4031, "z": 0.1271, "w": 0.8644 } }
    },
    {
      "uuid": "bad4babf-1c7d-430e-91ce-a88b55e429ed",
      "name": "Ground",
      "Material3D": { "material": "{{Asset:Assets/Grass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 80, "y": 1, "z": 80 } },
      "Transform3D": {}
    },
    {
      "uuid": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "House",
      "Transform3D": {}
    },
    {
      "uuid": "cdfa6801-ea86-4e78-954b-bd2d22c6afe3",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Wall left of the door",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.7, "y": 2.6, "z": 0.16 } },
      "Transform3D": { "position": { "x": -1.35, "y": 1.3, "z": -0.08 } }
    },
    {
      "uuid": "89ed0f6f-6f9c-4e80-9490-eaf6568dab0d",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Wall right of the door",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.75, "y": 2.6, "z": 0.16 } },
      "Transform3D": { "position": { "x": 1.325, "y": 1.3, "z": -0.08 } }
    },
    {
      "uuid": "b9a7961a-109d-48bd-b940-48ee99183c0c",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Wall over the door",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.95, "y": 0.55, "z": 0.16 } },
      "Transform3D": { "position": { "x": -0.025, "y": 2.325, "z": -0.08 } }
    },
    {
      "uuid": "83943698-9ca8-412e-9eab-bde9476084c9",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Left wall",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 2.6, "z": 2.44 } },
      "Transform3D": { "position": { "x": -2.12, "y": 1.3, "z": -1.38 } }
    },
    {
      "uuid": "9341c1c8-fa55-4575-9e12-a55c1da5f67a",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Right wall",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 2.6, "z": 2.44 } },
      "Transform3D": { "position": { "x": 2.12, "y": 1.3, "z": -1.38 } }
    },
    {
      "uuid": "0d96594f-b25f-4981-aff0-f2d8f2e7cd2a",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Back wall",
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.4, "y": 2.6, "z": 0.16 } },
      "Transform3D": { "position": { "x": 0, "y": 1.3, "z": -2.68 } }
    },
    {
      "uuid": "7169b780-d476-4371-83dc-91d6ffd228f3",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Roof",
      "Material3D": { "material": "{{Asset:Assets/Roof.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5, "y": 0.16, "z": 3.4 } },
      "Transform3D": { "position": { "x": 0, "y": 2.68, "z": -1.25 } }
    },
    {
      "uuid": "83270e6d-a24a-4b5e-91a7-efbc029a88ff",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Floor",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.08, "y": 0.06, "z": 2.52 } },
      "Transform3D": { "position": { "x": 0, "y": 0.03, "z": -1.27 } }
    },
    {
      "uuid": "001a17af-aafe-4b64-9d81-c2a591f30c8e",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Step",
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.4, "y": 0.06, "z": 0.8 } },
      "Transform3D": { "position": { "x": -0.025, "y": 0.03, "z": 0.4 } }
    },
    {
      "uuid": "e74f9f7f-3679-44b6-a6e7-b68c313583ac",
      "parent": "e677c0d0-03cf-467d-9c86-a9a81f68b1c3",
      "name": "Room light",
      "PointLight3D": { "color": { "r": 1, "g": 0.72, "b": 0.42, "a": 1 }, "intensity": 0, "range": 9, "radius": 0.08 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.9, "z": -1.3 } }
    },
    {
      "uuid": "ae6b08cc-3eb4-4306-a1f9-4b57ecae1675",
      "name": "Door",
      "Transform3D": { "position": { "x": -0.51, "y": 0.07, "z": 0.03 } }
    },
    {
      "uuid": "241ff7c8-154d-4ac2-949a-1f9f10d4ddb9",
      "parent": "ae6b08cc-3eb4-4306-a1f9-4b57ecae1675",
      "name": "Leaf",
      "Material3D": { "material": "{{Asset:Assets/DoorPaint.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.97, "y": 2, "z": 0.05 } },
      "Transform3D": { "position": { "x": 0.485, "y": 1, "z": 0 } }
    },
    {
      "uuid": "f896c21a-0aef-4633-9969-07dc63d2721f",
      "parent": "ae6b08cc-3eb4-4306-a1f9-4b57ecae1675",
      "name": "Knob",
      "Material3D": { "material": "{{Asset:Assets/Iron.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.04 },
      "Transform3D": { "position": { "x": 0.87, "y": 0.95, "z": 0.06 } }
    },
    {
      "uuid": "5e3ffc4c-dd57-4cf4-bdb6-af143ab75fec",
      "name": "Lamp",
      "Transform3D": { "position": { "x": 1.1, "y": 2.05, "z": 0 } }
    },
    {
      "uuid": "341b96ab-939a-4da7-8848-38fa1f410aa6",
      "parent": "5e3ffc4c-dd57-4cf4-bdb6-af143ab75fec",
      "name": "Arm",
      "Material3D": { "material": "{{Asset:Assets/Iron.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 0.03, "z": 0.3 } },
      "Transform3D": { "position": { "x": 0, "y": 0.07, "z": 0.15 } }
    },
    {
      "uuid": "046ae873-8144-48fd-ae39-d67ead46f0fb",
      "parent": "5e3ffc4c-dd57-4cf4-bdb6-af143ab75fec",
      "name": "Shade",
      "Material3D": { "material": "{{Asset:Assets/Iron.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.16, "height": 0.16 },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.3 } }
    },
    {
      "uuid": "61145a49-c719-4507-a798-b5b1e4fd9a7a",
      "parent": "5e3ffc4c-dd57-4cf4-bdb6-af143ab75fec",
      "name": "Lamp light",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Glow.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.05 },
      "Shadow3D": {},
      "SpotLight3D": { "color": { "r": 1, "g": 0.8, "b": 0.55, "a": 1 }, "intensity": 500, "range": 9, "radius": 0.05, "angle": 1.3, "blend": 0.6 },
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": 0.3 }, "rotation": { "x": -0.7071, "y": 0, "z": 0, "w": 0.7071 } }
    },
    {
      "uuid": "59179447-3eb5-4be6-a086-46b58c947661",
      "name": "Bench",
      "Transform3D": { "position": { "x": 1.4, "y": 0, "z": 0.35 } }
    },
    {
      "uuid": "fa5d8cdf-f664-457e-9b11-fe0c555aa19e",
      "parent": "59179447-3eb5-4be6-a086-46b58c947661",
      "name": "Seat",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.2, "y": 0.06, "z": 0.36 } },
      "Transform3D": { "position": { "x": 0, "y": 0.43, "z": 0 } }
    },
    {
      "uuid": "38c83395-c8ed-4271-b0d3-54502c65e6f1",
      "parent": "59179447-3eb5-4be6-a086-46b58c947661",
      "name": "Left leg",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.4, "z": 0.3 } },
      "Transform3D": { "position": { "x": -0.45, "y": 0.2, "z": 0 } }
    },
    {
      "uuid": "39e186f7-fb73-4b74-bbea-173b0f59bc2b",
      "parent": "59179447-3eb5-4be6-a086-46b58c947661",
      "name": "Right leg",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.4, "z": 0.3 } },
      "Transform3D": { "position": { "x": 0.45, "y": 0.2, "z": 0 } }
    },
    {
      "uuid": "48c9dae3-0ed0-4143-b049-9eb9c3722228",
      "name": "Tree",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.1, "height": 1.2 },
      "Transform3D": { "position": { "x": -3.1, "y": 0.6, "z": 0.7 } }
    },
    {
      "uuid": "9cb35475-c89f-4633-9949-cea572afa7e0",
      "parent": "48c9dae3-0ed0-4143-b049-9eb9c3722228",
      "name": "Crown",
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.75 },
      "Transform3D": { "position": { "x": 0, "y": 1.15, "z": 0 } }
    },
    {
      "uuid": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Stars",
      "scripts": [ { "type": "{{Namespace}}.Stars" } ],
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -30 } }
    },
    {
      "uuid": "269862d1-f773-455a-96b9-ebf6ef022118",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 1",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -9, "y": 9.6, "z": 0 } }
    },
    {
      "uuid": "cecd468a-cd78-4ef2-ac5c-c1f388b5d0e7",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 2",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": 4, "y": 11.4, "z": 0 } }
    },
    {
      "uuid": "36cc1720-55f0-456e-986c-e92c3394c97c",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 3",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -28, "y": 9.4, "z": 0 } }
    },
    {
      "uuid": "963294a7-6842-4872-a4be-d66aff0c4c3f",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 4",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -18, "y": 11.6, "z": 0 } }
    },
    {
      "uuid": "b670bd44-91e5-4d7f-906c-1e02ef30c50f",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 5",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": 8.5, "y": 8.2, "z": 0 } }
    },
    {
      "uuid": "11f59a36-1028-4d34-a4ac-2e30076aaff9",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 6",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -4, "y": 11.2, "z": 0 } }
    },
    {
      "uuid": "5a68cff5-b412-474e-9eeb-0fd0942872e4",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 7",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -23.5, "y": 10.6, "z": 0 } }
    },
    {
      "uuid": "3799ce50-0171-4acf-9a93-e9c421df03f1",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 8",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -0.5, "y": 9.2, "z": 0 } }
    },
    {
      "uuid": "589059f3-ec95-46db-b68b-f2f3ebf9e7da",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 9",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": 10.5, "y": 5, "z": 0 } }
    },
    {
      "uuid": "2c03b12d-325b-4099-9426-0d5fc98228ea",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 10",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -13.5, "y": 10.8, "z": 0 } }
    },
    {
      "uuid": "90e22c48-f863-4c12-81eb-8e9f2e330d29",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 11",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": 5.8, "y": 6.6, "z": 0 } }
    },
    {
      "uuid": "54dced48-9a62-4fbc-a9a7-7bc8558201d8",
      "parent": "6e817f20-e48c-4027-b1d6-162544d920f7",
      "name": "Star 12",
      "enabled": false,
      "Material3D": { "material": "{{Asset:Assets/Starlight.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Transform3D": { "position": { "x": -31, "y": 5.8, "z": 0 } }
    }
  ]
}
