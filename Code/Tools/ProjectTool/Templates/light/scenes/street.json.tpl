{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Street",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Wet ground", "About": "Each puddle shows what stands behind it, rough asphalt only a gleam: the rougher, the wider it spreads", "Source": "scenes/main.json: Reflections of the world's Global Illumination 3D; Assets/Pictures/Wet street.png says where it is smooth", "Middle": 0.62, "Climb": 0.2 }, { "type": "{{Namespace}}.Comparison", "LookWith": "fbe1eda3-6603-48da-95dc-70e066d75bfc", "LookWithout": "db0dd404-8ddb-4935-a9d4-190e79604784", "SaidWith": "With reflections", "SaidWithout": "Without them" } ]
    },
    {
      "uuid": "2ef76d35-4003-4b47-800a-8d0ddebc8a50",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "d56819be-7a9e-5ac8-8a89-78a265edc78e", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Wet street.mat3d}}" } },
        { "uuid": "fd3888d0-937a-5e57-84b0-cb8a185f2a70", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Black.mat3d}}" } },
        { "uuid": "85e94d50-1aa1-56fa-b8ec-d2f31e2b834a", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Bricks.mat3d}}" } },
        { "uuid": "a08add28-02e7-5709-8731-968235c5f1f4", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Bricks.mat3d}}" } },
        { "uuid": "2c9ada58-a03c-5ac5-84c1-0ccc86f8fc5c", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Bricks.mat3d}}" } }
      ]
    },
    {
      "uuid": "66f2a015-9a89-409b-985e-606a86d8a992",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Pavement",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Kerb.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Slab", "material": "{{Asset:Assets/Materials/Paint/Slab.mat3d}}" }, { "surface": "Kerb", "material": "{{Asset:Assets/Materials/Paint/Stone.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -1.1 } }
    },
    {
      "uuid": "0a896163-26a3-4cac-9195-382689c38fec",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Door",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cafe door.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Door", "material": "{{Asset:Assets/Materials/Paint/Teal.mat3d}}" }, { "surface": "Pane", "material": "{{Asset:Assets/Materials/Glow/Cafe panes.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" }, { "surface": "Stone", "material": "{{Asset:Assets/Materials/Paint/Stone.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.05, "y": 0.12, "z": -1.56 } }
    },
    {
      "uuid": "0a02586d-368e-4d4e-9ccb-4fa4e3a1a869",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Awning",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Awning.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Red stripe", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "White stripe", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.05, "y": 2.5, "z": -1.58 } }
    },
    {
      "uuid": "8bf3be9d-2dbd-425e-9c94-7aa2b8e4b79b",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Sign",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Neon cup.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Board", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Cup", "material": "{{Asset:Assets/Materials/Glow/Neon red.mat3d}}" }, { "surface": "Saucer", "material": "{{Asset:Assets/Materials/Glow/Neon cyan.mat3d}}" }, { "surface": "Steam", "material": "{{Asset:Assets/Materials/Glow/Neon white.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.45, "y": 1.42, "z": -1.57 } }
    },
    {
      "uuid": "6a5aa2d0-bbf3-4198-a7c3-e4268f820ff5",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cafe table.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" }, { "surface": "White", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.55, "y": 0.12, "z": -1 }, "rotation": { "x": 0, "y": 0.13053, "z": 0, "w": 0.99144 } }
    },
    {
      "uuid": "6d7cb014-64a2-4c07-bfef-d46ebdb5f7f6",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Hydrant",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Hydrant.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "White", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.72, "y": 0.12, "z": -0.78 }, "rotation": { "x": 0, "y": -0.17365, "z": 0, "w": 0.98481 }, "scale": { "x": 0.95, "y": 0.95, "z": 0.95 } }
    },
    {
      "uuid": "b773bf89-68a7-4c34-b32c-46f3c7e17430",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Red of the sign",
      "AreaLight3D": { "color": { "r": 1, "g": 0.27451, "b": 0.18824, "a": 1 }, "intensity": 420, "width": 0.7, "height": 0.45, "range": 4.6 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -0.5, "y": 1.32, "z": -1.42 }, "rotation": { "x": 0, "y": 1, "z": 0, "w": 0 } }
    },
    {
      "uuid": "ab492ba6-0e18-4680-add3-a0373b594ec3",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Blue of the sign",
      "AreaLight3D": { "color": { "r": 0.25098, "g": 0.84706, "b": 0.9098, "a": 1 }, "intensity": 150, "width": 0.8, "height": 0.12, "range": 3 },
      "Transform3D": { "position": { "x": -0.45, "y": 0.98, "z": -1.42 }, "rotation": { "x": 0, "y": 0.98481, "z": -0.17365, "w": 0 } }
    },
    {
      "uuid": "ee1d1fea-87c6-4cf5-8205-4b2f0182f1a7",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Light of the door",
      "AreaLight3D": { "color": { "r": 1, "g": 0.639, "b": 0.31, "a": 1 }, "intensity": 260, "width": 0.75, "height": 1.1, "range": 4.6 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.05, "y": 1.45, "z": -1.47 }, "rotation": { "x": 0, "y": 1, "z": 0, "w": 0 } }
    },
    {
      "uuid": "db0dd404-8ddb-4935-a9d4-190e79604784",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5, "maximum_ev100": 5, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32, "reflections": false }
    },
    {
      "uuid": "fbe1eda3-6603-48da-95dc-70e066d75bfc",
      "parent": "3d6c3b24-fd33-4111-9998-5e5d381b08a2",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5, "maximum_ev100": 5, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    }
  ]
}
