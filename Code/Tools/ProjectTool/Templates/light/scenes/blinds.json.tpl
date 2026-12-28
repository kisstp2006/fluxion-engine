{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Blinds",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "The sun is half a degree wide", "About": "The stripes are sharp near the blind and run into each other farther off, as each point of the sun throws a shadow of its own", "Source": "scenes/blinds.json: the Radius of the lamp that is the sun, 7 m behind the window" }, { "type": "{{Namespace}}.Comparison", "With": [ "3b395a87-b6ef-4f2c-85e2-78b11ab12242" ], "Without": [ "b2d477a3-004f-4abb-ba3d-d69906429ac6" ], "SaidWith": "As wide as the sun looks, half a degree", "SaidWithout": "As small as a star, and as bright" } ]
    },
    {
      "uuid": "359dbcc0-81bc-41a0-8012-2f9c7c67187a",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "c4a0afb7-7f14-564a-92e6-58f4e7ba2aa3", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" } },
        { "uuid": "20c753f1-bba5-59d0-803e-d31b2d94356d", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" } },
        { "uuid": "5eca9e02-11e1-595f-a150-95ac5a2192be", "path": "Right", "deleted": true }
      ]
    },
    {
      "uuid": "4cbdae74-7237-4298-b8b6-1b3d2b3f8a5e",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Wall below the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 0.71, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" },
      "Transform3D": { "position": { "x": 2.175, "y": 0.355, "z": 0 } }
    },
    {
      "uuid": "9e58fd0f-8dfb-436c-932b-be20613140c6",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Wall above the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 0.61, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" },
      "Transform3D": { "position": { "x": 2.175, "y": 2.295, "z": 0 } }
    },
    {
      "uuid": "74466b56-cc86-4db4-9f89-bbb8f94ce869",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Wall behind the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 1.28, "z": 0.68 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" },
      "Transform3D": { "position": { "x": 2.175, "y": 1.35, "z": -1.26 } }
    },
    {
      "uuid": "0ec66108-8dd5-4b35-935e-75eaff9cb2dc",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Wall before the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 1.28, "z": 1.08 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Ochre.mat3d}}" },
      "Transform3D": { "position": { "x": 2.175, "y": 1.35, "z": 1.06 } }
    },
    {
      "uuid": "5d11c795-1d4f-4b5f-a375-ee35b678fa5f",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Blinds",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Blinds.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Slats", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" }, { "surface": "Cords", "material": "{{Asset:Assets/Materials/Stuff/Rope.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 2.055, "y": 1.35, "z": -0.2 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "a55fc913-fe0d-4acf-80ce-84558fc7af32",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Evening outside",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 1.44, "y": 1, "z": 1.28 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Evening sun.mat3d}}" },
      "Transform3D": { "position": { "x": 2.262, "y": 1.35, "z": -0.2 }, "rotation": { "x": 0.5, "y": -0.5, "z": 0.5, "w": 0.5 } }
    },
    {
      "uuid": "6c0a9e6f-63a8-4330-bfd6-79891b7d69da",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Armchair",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Armchair.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Leather", "material": "{{Asset:Assets/Materials/Stuff/Leather.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.15, "y": 0, "z": -0.6 }, "rotation": { "x": 0, "y": 0.40674, "z": 0, "w": 0.91355 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "2daf4f3a-3157-49a0-bb12-2443a5aaaaf1",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Rug",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rug.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Pictures/Rug.mat3d}}" },
      "Transform3D": { "position": { "x": 0.1, "y": 0.012, "z": 0.1 }, "rotation": { "x": 0, "y": 0.06976, "z": 0, "w": 0.99756 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "6259cdcc-e2b9-4735-a8f7-c80b955bf4ae",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Cat",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cat.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Fur", "material": "{{Asset:Assets/Materials/Stuff/Fur.mat3d}}" }, { "surface": "Light fur", "material": "{{Asset:Assets/Materials/Stuff/Light fur.mat3d}}" }, { "surface": "Nose", "material": "{{Asset:Assets/Materials/Paint/Rose.mat3d}}" }, { "surface": "Eye", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.3, "y": 0.02, "z": -0.72 }, "rotation": { "x": 0, "y": 0.30071, "z": 0, "w": 0.95372 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "7b4a1542-ba7e-4482-a5c8-b8b3aae2f55c",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Round table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 1.3, "y": 0, "z": -1.05 } }
    },
    {
      "uuid": "84faf6d7-e64a-47e1-8955-dd9b8359ab9c",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Plant",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bow hemp.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Pot", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.3, "y": 0.62, "z": -1.05 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "b7df4430-5546-4522-a81a-ace711b2fe21",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Light of the sky",
      "AreaLight3D": { "color": { "r": 1, "g": 0.826, "b": 0.686, "a": 1 }, "intensity": 260, "width": 1.3, "height": 1.2, "range": 4 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.95, "y": 1.35, "z": -0.2 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "3b395a87-b6ef-4f2c-85e2-78b11ab12242",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Sun",
      "SpotLight3D": { "color": { "r": 1, "g": 0.695, "b": 0.431, "a": 1 }, "intensity": 30000, "unit": "candela", "range": 14, "radius": 0.032, "angle": 0.16, "blend": 0.1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 8.035, "y": 2.75, "z": 3.37 }, "rotation": { "x": -0.08759, "y": 0.48728, "z": 0.0492, "w": 0.86745 } }
    },
    {
      "uuid": "b2d477a3-004f-4abb-ba3d-d69906429ac6",
      "parent": "2b821ca8-f5e3-435d-ac01-743e7cb00ad4",
      "name": "Sun without a size",
      "enabled": false,
      "SpotLight3D": { "color": { "r": 1, "g": 0.695, "b": 0.431, "a": 1 }, "intensity": 30000, "unit": "candela", "range": 14, "radius": 0.001, "angle": 0.16, "blend": 0.1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 8.035, "y": 2.75, "z": 3.37 }, "rotation": { "x": -0.08759, "y": 0.48728, "z": 0.0492, "w": 0.86745 } }
    }
  ]
}
