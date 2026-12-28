{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "Colours",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Colours add up", "About": "Red, green and blue light together are white. Where the tree keeps one of them off, the other two are left", "Source": "scenes/colours.json: Color and Blend of the three spot lamps" }, { "type": "{{Namespace}}.Comparison", "With": [ "0f66c4f5-f923-405f-b12c-3d27303a63ae" ], "Without": [ "b4397de3-8412-4b20-bfd7-a9a1e7210856" ], "SaidWith": "Three lamps: one red, one green, one blue", "SaidWithout": "Three white lamps in their places" } ]
    },
    {
      "uuid": "3a85723d-c104-4558-adba-fd3708072d8b",
      "parent": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "3d1633b2-54a2-50b6-a844-251ca4d9b891", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } },
        { "uuid": "1b848af0-02de-5a3e-9eac-bbdc258fb046", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } },
        { "uuid": "2b8a7b80-400a-5325-8bf4-0e290a4a5c51", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } },
        { "uuid": "4d30c967-3e7d-5139-a416-32a13a74750f", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } },
        { "uuid": "58db2169-4080-57fc-a400-54a58154a26e", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } }
      ]
    },
    {
      "uuid": "9fd611f8-f58c-44eb-b6b6-2ba0bd0f79d2",
      "parent": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "Paper",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cove.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Paper.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.005, "z": 0 } }
    },
    {
      "uuid": "d8fe9f44-24e6-4c80-badc-f13b874d3959",
      "parent": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "Tree",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tree.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Pot", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.35 }, "rotation": { "x": 0, "y": 0.13053, "z": 0, "w": 0.99144 }, "scale": { "x": 0.86, "y": 0.86, "z": 0.86 } }
    },
    {
      "uuid": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "parent": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "Coloured lamps",
      "Transform3D": {}
    },
    {
      "uuid": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "parent": "ed2480ee-ef27-4709-b957-812a8b423583",
      "name": "White lamps",
      "enabled": false,
      "Transform3D": {}
    },
    {
      "uuid": "5510f04c-4b1d-4ec9-a216-9fdaf278b9a3",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Red lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/Red lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.05, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": 0.96831, "z": 0, "w": 0.24976 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "21a56641-297a-4904-a4b3-94247aecf9bf",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Red light",
      "SpotLight3D": { "color": { "r": 1, "g": 0.04706, "b": 0.01569, "a": 1 }, "intensity": 10500, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -1.05, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.21878, "y": -0.20482, "z": 0.04703, "w": 0.95288 } }
    },
    {
      "uuid": "ab8f4468-9463-44cb-9559-9a252b1d4562",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/White lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.05, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": 0.96831, "z": 0, "w": 0.24976 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "e16c284d-f8b8-4d2a-8476-be9111548b98",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Light",
      "SpotLight3D": { "color": { "r": 1, "g": 0.807, "b": 0.651, "a": 1 }, "intensity": 4200, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -1.05, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.21878, "y": -0.20482, "z": 0.04703, "w": 0.95288 } }
    },
    {
      "uuid": "e73766ee-69b4-4eaf-b34c-65e3517c7658",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Green lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/Green lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": -1, "z": 0, "w": 0 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "8c8a0705-5988-48bf-9370-65c7b580cdce",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Green light",
      "SpotLight3D": { "color": { "r": 0.01569, "g": 1, "b": 0.06275, "a": 1 }, "intensity": 9600, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.24192, "y": 0, "z": 0, "w": 0.9703 } }
    },
    {
      "uuid": "1fc01ea1-c7a6-466f-b79f-390458060e12",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/White lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": -1, "z": 0, "w": 0 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "2c243f76-e680-4d11-926f-572cd970b6c1",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Light",
      "SpotLight3D": { "color": { "r": 1, "g": 0.807, "b": 0.651, "a": 1 }, "intensity": 4200, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.24192, "y": 0, "z": 0, "w": 0.9703 } }
    },
    {
      "uuid": "1f237ad2-2fc2-44ad-a3a9-85dca9372aa8",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Blue lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/Blue lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.05, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": -0.96831, "z": 0, "w": 0.24976 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "260960ea-5eab-442a-b119-d441bd09d740",
      "parent": "0f66c4f5-f923-405f-b12c-3d27303a63ae",
      "name": "Blue light",
      "SpotLight3D": { "color": { "r": 0.04706, "g": 0.07843, "b": 1, "a": 1 }, "intensity": 10800, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.05, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.21878, "y": 0.20482, "z": -0.04703, "w": 0.95288 } }
    },
    {
      "uuid": "7d49712a-7f12-4b09-9c7f-037707165865",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Footlight.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Housing", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glow/White lens.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.05, "y": 0, "z": 1.2 }, "rotation": { "x": 0, "y": -0.96831, "z": 0, "w": 0.24976 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "975b9d7a-0236-4230-8875-5167f8e4314c",
      "parent": "b4397de3-8412-4b20-bfd7-a9a1e7210856",
      "name": "Light",
      "SpotLight3D": { "color": { "r": 1, "g": 0.807, "b": 0.651, "a": 1 }, "intensity": 4200, "range": 5.6, "radius": 0.03, "angle": 0.85, "blend": 0.7 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.05, "y": 0.16, "z": 1.15 }, "rotation": { "x": 0.21878, "y": 0.20482, "z": -0.04703, "w": 0.95288 } }
    }
  ]
}
