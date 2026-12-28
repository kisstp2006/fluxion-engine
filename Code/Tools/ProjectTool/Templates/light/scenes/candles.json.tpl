{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Candles",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "An eye and a film", "About": "Bright things glow over their edges, the corners are darker and the dark has a grain: that is how a film sees by candle light", "Source": "scenes/candles.json: Lens 3D and the world's Environment in the look with it" }, { "type": "{{Namespace}}.Comparison", "LookWith": "73825237-8004-4ad6-b86e-431c81468e84", "LookWithout": "f96bfc8e-826d-4daa-9541-ec7832ccda2a", "SaidWith": "With glow, dark corners and grain", "SaidWithout": "Just as it is" } ]
    },
    {
      "uuid": "bc253435-92a0-4ce1-b89e-c54aae4e901a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "b1e00894-862e-5a14-bb45-4e8fbdae1a6d", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark boards.mat3d}}" } },
        { "uuid": "9410c12d-5fe1-5eeb-a500-9d578e44bcf9", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Stone.mat3d}}" } },
        { "uuid": "ecd2ec5f-facc-582b-93dd-1797f88b8fd7", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Stone.mat3d}}" } },
        { "uuid": "aa9a56a1-8113-56e9-aa01-6aa6fcc70f1b", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Stone.mat3d}}" } },
        { "uuid": "1528567f-146f-516d-ac7b-0631de3936a4", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Stone.mat3d}}" } }
      ]
    },
    {
      "uuid": "73a70b96-1cf7-42ef-a9ec-f7aa434bbe6a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Steps",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Candle steps.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Lacquer.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.35 } }
    },
    {
      "uuid": "573ab9c4-a018-44f2-b771-a4287bd4113d",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Low candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Low candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.05, "y": 0.22, "z": -0.35 }, "rotation": { "x": 0, "y": -0.73432, "z": 0, "w": 0.6788 } }
    },
    {
      "uuid": "20512f63-200e-4f70-a290-6cb57f24e4cb",
      "parent": "573ab9c4-a018-44f2-b771-a4287bd4113d",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.105, "z": 0 } }
    },
    {
      "uuid": "ab06281c-d963-43be-ba30-fb0f268650ed",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Candle",
      "instance": "{{Asset:scenes/candle.json}}",
      "Transform3D": { "position": { "x": -0.42, "y": 0.22, "z": -0.35 }, "rotation": { "x": 0, "y": -0.32392, "z": 0, "w": 0.94609 } }
    },
    {
      "uuid": "08310a8d-2a19-46a4-a842-4dd82004bfc9",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Low candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Low candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.38, "y": 0.22, "z": -0.35 }, "rotation": { "x": 0, "y": 0.29404, "z": 0, "w": 0.95579 } }
    },
    {
      "uuid": "20512f63-200e-4f70-a290-6cb57f24e4cb",
      "parent": "08310a8d-2a19-46a4-a842-4dd82004bfc9",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.105, "z": 0 } }
    },
    {
      "uuid": "14dd01c2-b54b-4287-98e2-dacdb2c1a5d0",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Candle",
      "instance": "{{Asset:scenes/candle.json}}",
      "Transform3D": { "position": { "x": 0.98, "y": 0.22, "z": -0.35 }, "rotation": { "x": 0, "y": 0.69591, "z": 0, "w": 0.71813 } }
    },
    {
      "uuid": "b15af6cf-7fe1-4ce2-9d0e-b722cc8f5922",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Tall candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tall candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.8, "y": 0.44, "z": -0.65 }, "rotation": { "x": 0, "y": -0.58779, "z": 0, "w": 0.80902 } }
    },
    {
      "uuid": "d79db084-afae-4ea4-a2ab-85a1f4edeede",
      "parent": "b15af6cf-7fe1-4ce2-9d0e-b722cc8f5922",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.307, "z": 0 } }
    },
    {
      "uuid": "8bf76aa2-ecdd-4dae-bf6a-30730370cd5a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Low candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Low candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.1, "y": 0.44, "z": -0.65 }, "rotation": { "x": 0, "y": -0.07846, "z": 0, "w": 0.99692 } }
    },
    {
      "uuid": "20512f63-200e-4f70-a290-6cb57f24e4cb",
      "parent": "8bf76aa2-ecdd-4dae-bf6a-30730370cd5a",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.105, "z": 0 } }
    },
    {
      "uuid": "303fb2a1-fbea-4103-92b1-6a5887666d8a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Tall candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tall candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.62, "y": 0.44, "z": -0.65 }, "rotation": { "x": 0, "y": 0.46793, "z": 0, "w": 0.88377 } }
    },
    {
      "uuid": "d79db084-afae-4ea4-a2ab-85a1f4edeede",
      "parent": "303fb2a1-fbea-4103-92b1-6a5887666d8a",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.307, "z": 0 } }
    },
    {
      "uuid": "b2558881-342f-4317-be67-34bca3a00932",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Candle",
      "instance": "{{Asset:scenes/candle.json}}",
      "Transform3D": { "position": { "x": -0.5, "y": 0.66, "z": -0.95 }, "rotation": { "x": 0, "y": -0.38268, "z": 0, "w": 0.92388 } }
    },
    {
      "uuid": "5a8f9bcc-6e50-4be7-ac77-8e7fe216de78",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Tall candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tall candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.18, "y": 0.66, "z": -0.95 }, "rotation": { "x": 0, "y": 0.1409, "z": 0, "w": 0.99002 } }
    },
    {
      "uuid": "d79db084-afae-4ea4-a2ab-85a1f4edeede",
      "parent": "5a8f9bcc-6e50-4be7-ac77-8e7fe216de78",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.307, "z": 0 } }
    },
    {
      "uuid": "0423d4e2-84ab-443e-b673-943a6a7530f1",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Low candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Low candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.78, "y": 0.66, "z": -0.95 }, "rotation": { "x": 0, "y": 0.57501, "z": 0, "w": 0.81815 } }
    },
    {
      "uuid": "20512f63-200e-4f70-a290-6cb57f24e4cb",
      "parent": "0423d4e2-84ab-443e-b673-943a6a7530f1",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.105, "z": 0 } }
    },
    {
      "uuid": "dd4c64a2-40b5-4060-b892-f7be61757a90",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Tall candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tall candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.2, "y": 0.88, "z": -1.25 }, "rotation": { "x": 0, "y": -0.15643, "z": 0, "w": 0.98769 } }
    },
    {
      "uuid": "d79db084-afae-4ea4-a2ab-85a1f4edeede",
      "parent": "dd4c64a2-40b5-4060-b892-f7be61757a90",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.307, "z": 0 } }
    },
    {
      "uuid": "a5cdf3d6-f33a-4e40-9049-13ca6cd9129a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Candle",
      "instance": "{{Asset:scenes/candle.json}}",
      "Transform3D": { "position": { "x": 0.45, "y": 0.88, "z": -1.25 }, "rotation": { "x": 0, "y": 0.34612, "z": 0, "w": 0.93819 } }
    },
    {
      "uuid": "53a9d07c-56d7-4122-aed8-63e513858090",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Light of four candles",
      "PointLight3D": { "color": { "r": 1, "g": 0.517, "b": 0, "a": 1 }, "intensity": 60, "range": 4, "radius": 0.02 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -0.75, "y": 1.12, "z": -0.12 } },
      "scripts": [ { "type": "{{Namespace}}.Flickers", "Lamp": "53a9d07c-56d7-4122-aed8-63e513858090" } ]
    },
    {
      "uuid": "4c29b826-36cd-4cd3-a809-3a9708c2a4c1",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Light of four candles",
      "PointLight3D": { "color": { "r": 1, "g": 0.517, "b": 0, "a": 1 }, "intensity": 60, "range": 4, "radius": 0.02 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.62, "z": -0.75 } },
      "scripts": [ { "type": "{{Namespace}}.Flickers", "Lamp": "4c29b826-36cd-4cd3-a809-3a9708c2a4c1" } ]
    },
    {
      "uuid": "4a2db266-41e3-4d79-9c2c-02182b84d9d2",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Light of four candles",
      "PointLight3D": { "color": { "r": 1, "g": 0.517, "b": 0, "a": 1 }, "intensity": 60, "range": 4, "radius": 0.02 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0.75, "y": 1.12, "z": -0.12 } },
      "scripts": [ { "type": "{{Namespace}}.Flickers", "Lamp": "4a2db266-41e3-4d79-9c2c-02182b84d9d2" } ]
    },
    {
      "uuid": "73825237-8004-4ad6-b86e-431c81468e84",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 2.4, "maximum_ev100": 2.4, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "Lens3D": { "vignette": 0.75, "vignette_reach": 1.3, "film_grain": 0.55, "chromatic_aberration": 0.012 },
      "Environment": { "ambient_intensity": 0, "glow": true, "glow_intensity": 0.22, "glow_spread": 0.85 },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32, "screen_space": false }
    },
    {
      "uuid": "f96bfc8e-826d-4daa-9541-ec7832ccda2a",
      "parent": "79257394-a69a-4bcc-b77f-ce7c6c1ad368",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 2.4, "maximum_ev100": 2.4, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "Lens3D": { },
      "Environment": { "ambient_intensity": 0, "glow": false },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32, "screen_space": false }
    }
  ]
}
