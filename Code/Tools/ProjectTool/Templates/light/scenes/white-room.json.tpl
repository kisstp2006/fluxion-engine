{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "White room",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Light from everywhere", "About": "Only the ceiling shines. All else is lit by what it lights: red from the red wall, green from the green one", "Source": "scenes/main.json: Global Illumination 3D of the world; here its Intensity is 1, and 0 without", "Middle": 1.02, "Climb": 0.03 }, { "type": "{{Namespace}}.Comparison", "LookWithout": "d2c36817-7333-4cd2-9b35-f6e1ae80cb89", "SaidWith": "With the light that walls throw back", "SaidWithout": "Only where the lamp itself shines" } ]
    },
    {
      "uuid": "964bf7b1-0be7-4ead-ad6a-dd8c55f4cd44",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "fbf45678-fd0e-5ce7-bacd-634ebffae2ca", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Plaster.mat3d}}" } },
        { "uuid": "f46bb8b8-db7f-5dab-b059-f7bc45e49164", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Red.mat3d}}" } },
        { "uuid": "690ed22e-7f17-5227-bbd3-39c06d2c9c02", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Green.mat3d}}" } }
      ]
    },
    {
      "uuid": "144b1562-aae0-4915-8c05-7e3224a159ee",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Arch",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Arch.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Plaster.mat3d}}" },
      "Transform3D": { "position": { "x": -0.82, "y": 0, "z": -0.75 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 }, "scale": { "x": 0.92, "y": 0.92, "z": 0.92 } }
    },
    {
      "uuid": "5ef43601-16d4-4e05-808e-7af54f4d27a2",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Stairs",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Stair.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Plaster.mat3d}}" },
      "Transform3D": { "position": { "x": 0.12, "y": 0, "z": -1.05 } }
    },
    {
      "uuid": "bbc8e1d9-acd9-4950-8251-28660542ac8f",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Ball",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.36 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Plaster.mat3d}}" },
      "Transform3D": { "position": { "x": 0.25, "y": 0.36, "z": 0.35 } }
    },
    {
      "uuid": "27f80e92-35ca-4a5c-b46d-052a94d10e25",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Cactus",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cactus.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Cactus", "material": "{{Asset:Assets/Materials/Stuff/Cactus.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.35, "y": 0, "z": 0.35 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "ff853c79-605f-40c5-b197-50f5b144f5aa",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Shining ceiling",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 1.5, "y": 1, "z": 1.1 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Ceiling pane.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.592, "z": 0.1 }, "rotation": { "x": 1, "y": 0, "z": 0, "w": 0 } }
    },
    {
      "uuid": "90ab0190-9246-4c5a-a9fc-f729fe47fbdb",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Lamp",
      "AreaLight3D": { "color": { "r": 1, "g": 0.878, "b": 0.78, "a": 1 }, "intensity": 3700, "width": 1.5, "height": 1.1, "range": 4.6 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 2.58, "z": 0.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "d2c36817-7333-4cd2-9b35-f6e1ae80cb89",
      "parent": "c59bdf33-42d1-4bba-8fc7-c0a68d9c10c4",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5.3, "maximum_ev100": 5.3, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32, "intensity": 0 }
    }
  ]
}
