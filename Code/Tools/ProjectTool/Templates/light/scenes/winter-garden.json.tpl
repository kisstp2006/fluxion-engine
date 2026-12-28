{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Winter garden",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Light in the air", "About": "Mist throws light aside: so a beam can be seen from beside it, and the bars of the skylight cut it into many", "Source": "scenes/winter-garden.json: Density of the fog volume", "Middle": 1.02, "Climb": 0.03 }, { "type": "{{Namespace}}.Comparison", "With": [ "c1d9b6bb-f9c0-40a4-92ba-9943ecc9b3e2" ], "LookWith": "4a09b0c5-d9aa-4029-a2c5-8e2fa1f0038d", "LookWithout": "056b53fd-3e4a-4ec5-9a95-18aaa552075e", "SaidWith": "Mist: each metre of it hides a tenth", "SaidWithout": "Clear air" } ]
    },
    {
      "uuid": "9848c25f-6afc-4be3-83ff-396161721fb8",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "275a4580-0acb-59df-b51f-711a1b2037a4", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Tiles.mat3d}}" } },
        { "uuid": "bf1cd267-25bf-5fba-9a55-6049766125c9", "path": "Ceiling", "deleted": true },
        { "uuid": "b2ab7b12-6a4e-5553-b8b1-f31717f2f91d", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Sage.mat3d}}" } },
        { "uuid": "3b69ebb3-8778-5f51-aea1-7b48a7c9d9ad", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Sage.mat3d}}" } },
        { "uuid": "18519d85-6305-5c4e-b4e8-5edde5a31cde", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Sage.mat3d}}" } }
      ]
    },
    {
      "uuid": "ce7f0976-0059-4ae4-8922-d6507f6c8b59",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Roof to the left",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.21, "y": 0.2, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": -1.645, "y": 2.7, "z": 0 } }
    },
    {
      "uuid": "0c51c495-9428-4225-a7d7-dc09d1d59f91",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Roof to the right",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.21, "y": 0.2, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 1.645, "y": 2.7, "z": 0 } }
    },
    {
      "uuid": "f3b50aeb-8376-4846-83d9-d172d3b988ed",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Roof before the light",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.08, "y": 0.2, "z": 1.01 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.7, "z": 1.095 } }
    },
    {
      "uuid": "28994e47-7049-4d9e-bcdc-81852b9edd15",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Roof behind the light",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.08, "y": 0.2, "z": 0.51 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.7, "z": -1.345 } }
    },
    {
      "uuid": "45889a27-c4ea-46f8-bd67-1bdb64caf5d8",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Skylight",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Skylight.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.75, "z": -0.25 } }
    },
    {
      "uuid": "fad79ee9-a37a-44e8-8c2e-9979d39de4b9",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Orange tree",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Orange tree.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Stuff/Bark.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" }, { "surface": "Orange", "material": "{{Asset:Assets/Materials/Stuff/Orange.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.05, "y": 0, "z": -0.35 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } }
    },
    {
      "uuid": "9ac387e4-7ea8-4cf8-8813-29b964f35795",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Fern",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Fern.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.25, "y": 0, "z": 0.1 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "4162dc16-89b7-441f-8d2b-fa930a793917",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Small fern",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Fern.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.4, "y": 0, "z": -0.85 }, "rotation": { "x": 0, "y": 0.57358, "z": 0, "w": 0.81915 } }
    },
    {
      "uuid": "8f99d990-5220-491a-aa4d-09bb645ec474",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Watering can",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Watering can.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Zinc.mat3d}}" },
      "Transform3D": { "position": { "x": 0.95, "y": 0, "z": 0.45 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 } }
    },
    {
      "uuid": "4044eef6-9a36-4338-9119-ed93066e608f",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Bench",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bench.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Boards", "material": "{{Asset:Assets/Materials/Stuff/Oak.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1, "y": 0, "z": -1.2 } }
    },
    {
      "uuid": "cfac9dc3-44ba-4899-8b48-48ee194a81ca",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Sun over the skylight",
      "SpotLight3D": { "color": { "r": 1, "g": 0.807, "b": 0.651, "a": 1 }, "intensity": 520000, "unit": "candela", "range": 26, "radius": 0.056, "angle": 0.12, "blend": 0.1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 3.6, "y": 14.5, "z": -4.4 }, "rotation": { "x": -0.18775, "y": 0.79039, "z": 0.50296, "w": 0.29505 } }
    },
    {
      "uuid": "62e445e8-db99-4051-b9cc-327f9dcedcce",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Light of the sky",
      "AreaLight3D": { "color": { "r": 1, "g": 0.997, "b": 0.981, "a": 1 }, "intensity": 420, "width": 1.8, "height": 1.4, "range": 4 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 2.66, "z": -0.25 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "c1d9b6bb-f9c0-40a4-92ba-9943ecc9b3e2",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Mist",
      "FogVolume": { "size": { "x": 4.1, "y": 2.75, "z": 3.1 }, "density": 0.105, "color": { "r": 1, "g": 0.98, "b": 0.94, "a": 1 }, "edge_fade": 0.05, "noise_strength": 0.35, "noise_scale": 0.9, "wind": { "x": 0.08, "y": 0.03, "z": 0.02 } },
      "Transform3D": { "position": { "x": 0, "y": 1.35, "z": 0 } }
    },
    {
      "uuid": "4a09b0c5-d9aa-4029-a2c5-8e2fa1f0038d",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 6, "maximum_ev100": 6, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    },
    {
      "uuid": "056b53fd-3e4a-4ec5-9a95-18aaa552075e",
      "parent": "3d8c5279-3cff-4b9e-8660-7f89aa8ed41a",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 6, "maximum_ev100": 6, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    }
  ]
}
