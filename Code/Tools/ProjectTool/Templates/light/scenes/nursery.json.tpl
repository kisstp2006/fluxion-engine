{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Nursery",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "A lamp that throws a picture", "About": "A picture round the lamp lets light through where it is bright: stars and a moon go over the walls", "Source": "scenes/nursery.json: the Cookie of the lamp, Assets/Pictures/Stars.png" }, { "type": "{{Namespace}}.Comparison", "With": [ "c4f67fc6-afed-4a34-b365-a46a71d2307f" ], "Without": [ "8410d1a3-705d-489a-bb0b-69a9c92e91a5" ], "SaidWith": "9000 lm behind a picture that keeps most of it back", "SaidWithout": "A lamp of 700 lm without a picture" } ]
    },
    {
      "uuid": "bee5d13a-8dd3-4903-9e7b-022d3c14b78d",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "0dad3d64-4b9c-502c-9a49-5b3c1dc8febf", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Night.mat3d}}" } },
        { "uuid": "d1e2d1c3-400d-54ad-98b8-eaa9a12138bf", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Night.mat3d}}" } },
        { "uuid": "4952d421-b31a-5cff-92bb-f08d445daf9b", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Night.mat3d}}" } }
      ]
    },
    {
      "uuid": "0ec3feea-5b03-4ed9-b4ca-2db0e3767caa",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Pennants",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pennants.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cord", "material": "{{Asset:Assets/Materials/Stuff/Rope.mat3d}}" }, { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Teal", "material": "{{Asset:Assets/Materials/Paint/Teal.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 2.4, "z": -1.5 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "879ed2d9-ce5d-4753-a073-fc495f80fe95",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Rocking horse",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rocking horse.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Horse", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Mane", "material": "{{Asset:Assets/Materials/Stuff/Dark mane.mat3d}}" }, { "surface": "Eye", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Rocker", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" }, { "surface": "Saddle", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.85, "y": 0, "z": -0.45 }, "rotation": { "x": 0, "y": -0.24192, "z": 0, "w": 0.9703 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "c6d92fce-7cd1-445d-a05d-f68e07f7e2b5",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Toy blocks",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Toy blocks.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" }, { "surface": "Teal", "material": "{{Asset:Assets/Materials/Paint/Teal.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.05, "y": 0.07, "z": 0.45 }, "rotation": { "x": 0, "y": 0.21644, "z": 0, "w": 0.9763 } }
    },
    {
      "uuid": "cb2e21de-3ee5-4fec-b77f-e20d4a09191e",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Rug",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rug.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Pictures/Rug.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.012, "z": 0.1 }, "scale": { "x": 1.2, "y": 1.2, "z": 1.2 } }
    },
    {
      "uuid": "45dcabdc-3167-475c-8641-553c9944b5ce",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Round table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": -0.62, "y": 0, "z": -0.35 }, "scale": { "x": 0.85, "y": 0.85, "z": 0.85 } }
    },
    {
      "uuid": "8f467b50-7754-4c39-bf64-f82fe3b5e979",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Foot of the lantern",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lantern foot.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": -0.62, "y": 0.527, "z": -0.35 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "af91040c-a7b2-4a4e-ae47-5c7cbe75e2fd",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Globe",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.085 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Star globe.mat3d}}" },
      "Transform3D": { "position": { "x": -0.62, "y": 0.66, "z": -0.35 } }
    },
    {
      "uuid": "c6978dab-8582-4e15-bcb5-9225933247fc",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Picture",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Picture frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Picture", "material": "{{Asset:Assets/Materials/Pictures/Evening.mat3d}}" }, { "surface": "Frame", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.4, "y": 1.5, "z": -1.59 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "c4f67fc6-afed-4a34-b365-a46a71d2307f",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Lamp with stars",
      "PointLight3D": { "color": { "r": 1, "g": 0.766, "b": 0.574, "a": 1 }, "intensity": 9000, "range": 4.6, "radius": 0.004, "cookie": "{{Asset:Assets/Pictures/Stars.png}}" },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -0.62, "y": 0.66, "z": -0.35 } },
      "scripts": [ { "type": "{{Namespace}}.GoesRound", "Stand": "d30edf9c-9297-4087-b46e-ecab9238843e", "Seconds": 90, "SecondsSeen": 40 } ]
    },
    {
      "uuid": "8410d1a3-705d-489a-bb0b-69a9c92e91a5",
      "parent": "d30edf9c-9297-4087-b46e-ecab9238843e",
      "name": "Lamp without a picture",
      "enabled": false,
      "PointLight3D": { "color": { "r": 1, "g": 0.72, "b": 0.483, "a": 1 }, "intensity": 700, "range": 4.6, "radius": 0.05 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -0.62, "y": 0.66, "z": -0.35 } }
    }
  ]
}
