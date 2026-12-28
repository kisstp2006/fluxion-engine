{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Boathouse",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "From the dark into the bright", "About": "Outside it is a hundred times as bright as in here. The camera turns itself down as an eye does, and the sea comes out of the white", "Source": "scenes/boathouse.json: the Mode and the limits of Exposure 3D in the look with it" }, { "type": "{{Namespace}}.Comparison", "LookWith": "c1d3c043-218b-483a-b903-0774d16bbc37", "LookWithout": "070e60be-ce7f-4ae9-b1b2-69c81600feb5", "SaidWith": "Exposed for what is seen", "SaidWithout": "Left as it was for the dark room" }, { "type": "{{Namespace}}.OpensWhileSeen", "Left": "733e46c4-79e8-41fa-ae2a-59229480f509", "Right": "b09fb5cc-bf09-49f6-8622-42d73e2ddd34" } ]
    },
    {
      "uuid": "e4606deb-f70e-4238-aff1-75f58915d936",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "a980e381-0b6e-5f48-93b5-3c4f9035273e", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark boards.mat3d}}" } },
        { "uuid": "704ce9df-44f9-5f24-ac7d-6df4146ecb56", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" } },
        { "uuid": "c3b090ac-30be-56c5-aa81-9d5aaeb00ed8", "path": "Back", "deleted": true },
        { "uuid": "7f1ae831-066b-5b18-9d66-5e51fe14204a", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" } },
        { "uuid": "4b1ad025-c398-5ae3-853b-b27b90156b56", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" } }
      ]
    },
    {
      "uuid": "c22eb687-7196-4482-8b34-b01ec89f136e",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Wall to the left",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.39, "y": 3, "z": 0.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" },
      "Transform3D": { "position": { "x": -1.555, "y": 1.3, "z": -1.7 } }
    },
    {
      "uuid": "3776e020-4f1c-4807-967a-d1249e9c2c68",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Wall to the right",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.39, "y": 3, "z": 0.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" },
      "Transform3D": { "position": { "x": 1.555, "y": 1.3, "z": -1.7 } }
    },
    {
      "uuid": "d7eb151a-7470-4126-af20-4b7dd73642b5",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Wall above the door",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.72, "y": 0.68, "z": 0.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Weathered boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.46, "z": -1.7 } }
    },
    {
      "uuid": "a49c9d12-e8fb-416d-a3b6-648a196edae5",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Sill",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.72, "y": 0.2, "z": 0.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": -1.7 } }
    },
    {
      "uuid": "733e46c4-79e8-41fa-ae2a-59229480f509",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Left half of the door",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Left door.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Boards", "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.86, "y": 0.01, "z": -1.66 } }
    },
    {
      "uuid": "b09fb5cc-bf09-49f6-8622-42d73e2ddd34",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Right half of the door",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Right door.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Boards", "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.86, "y": 0.01, "z": -1.66 } }
    },
    {
      "uuid": "d2a00286-f14d-413c-8687-020f44ad0865",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Lintel",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.92, "y": 0.14, "z": 0.03 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.15, "z": -1.585 } }
    },
    {
      "uuid": "88e7404f-0174-4ba9-99ac-4df34a721c4f",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Threshold",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.92, "y": 0.03, "z": 0.03 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.015, "z": -1.585 } }
    },
    {
      "uuid": "d49eeea8-6d6c-4ded-9a7d-2f40eb3fa3ba",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Jamb",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.12, "y": 2.12, "z": 0.03 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" },
      "Transform3D": { "position": { "x": -0.89, "y": 1.06, "z": -1.585 } }
    },
    {
      "uuid": "700ebcf7-e53d-4711-b664-6b06cefc693d",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Jamb",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.12, "y": 2.12, "z": 0.03 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Grey boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0.89, "y": 1.06, "z": -1.585 } }
    },
    {
      "uuid": "f3309afa-0a29-4e9d-b96c-8fe73d8fd0a8",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Sea",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 3.6, "y": 1, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Pictures/Sea.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": -3 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "20f66031-3d15-4066-8075-f4812511a3d8",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Light of the day",
      "SpotLight3D": { "color": { "r": 1, "g": 0.938, "b": 0.883, "a": 1 }, "intensity": 90000, "unit": "candela", "range": 13, "radius": 0.35, "angle": 0.3, "blend": 0.3 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0.9, "y": 3.4, "z": -6.4 }, "rotation": { "x": -0.0216, "y": 0.96914, "z": 0.2277, "w": 0.09195 } }
    },
    {
      "uuid": "c4174a65-7a3d-4dc9-8ed2-692183677662",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Boat",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Boat.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Hull", "material": "{{Asset:Assets/Materials/Paint/Boat.mat3d}}" }, { "surface": "Inside", "material": "{{Asset:Assets/Materials/Paint/Teal.mat3d}}" }, { "surface": "Rim", "material": "{{Asset:Assets/Materials/Stuff/Oak.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.1, "y": 0.45, "z": 0.15 }, "rotation": { "x": 0, "y": 0.51504, "z": 0, "w": 0.85717 } }
    },
    {
      "uuid": "62d97bfb-1049-4937-bf92-f477139ce547",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Trestle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Trestle.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 0.12, "y": 0, "z": -0.3 }, "rotation": { "x": 0, "y": 0.51504, "z": 0, "w": 0.85717 } }
    },
    {
      "uuid": "13ad3c54-a1ff-4afd-8769-ea2f9ba98c89",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Other trestle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Trestle.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": -0.35, "y": 0, "z": 0.6 }, "rotation": { "x": 0, "y": 0.51504, "z": 0, "w": 0.85717 } }
    },
    {
      "uuid": "2d200043-9ee1-4445-9da0-1554bb690c25",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Oars",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Oars.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Stuff/Oak.mat3d}}" }, { "surface": "Blade", "material": "{{Asset:Assets/Materials/Stuff/Oak.mat3d}}" }, { "surface": "Leather", "material": "{{Asset:Assets/Materials/Stuff/Leather.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.55, "y": 0, "z": -1.12 } }
    },
    {
      "uuid": "7f9c207d-002c-4e91-8f43-c13c7ff07303",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Lifebelt",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lifebelt.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "White", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Cord", "material": "{{Asset:Assets/Materials/Stuff/Rope.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.5, "y": 1.55, "z": -1.53 } }
    },
    {
      "uuid": "6a6fe68c-a816-4fe5-95bd-4bd4663dd992",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Rope",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rope.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Rope.mat3d}}" },
      "Transform3D": { "position": { "x": 1.35, "y": 0, "z": 0.2 } }
    },
    {
      "uuid": "81edbff4-c8c5-4846-ba90-0ce148ffc887",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Lantern",
      "PointLight3D": { "color": { "r": 1, "g": 0.591, "b": 0.197, "a": 1 }, "intensity": 420, "range": 4.2, "radius": 0.04 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.1, "y": 2.15, "z": 0.5 } }
    },
    {
      "uuid": "fa39d58b-851d-43a6-a02b-cd0e576bd2e2",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Glass of the lantern",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.05 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Opal globe.mat3d}}" },
      "Transform3D": { "position": { "x": 1.1, "y": 2.15, "z": 0.5 } }
    },
    {
      "uuid": "c1d3c043-218b-483a-b903-0774d16bbc37",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 4.5, "maximum_ev100": 11.5, "metering": "spot", "darkest_ignored": 0.5, "brightest_ignored": 0.05, "adapt_to_bright": 1.2, "adapt_to_dark": 1, "local": false }
    },
    {
      "uuid": "070e60be-ce7f-4ae9-b1b2-69c81600feb5",
      "parent": "e09b1424-4324-48fa-96b8-42d2f3cc7f13",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 4.5, "maximum_ev100": 4.5, "adapt_to_bright": 4, "adapt_to_dark": 4, "local": false }
    }
  ]
}
