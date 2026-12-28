{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "House",
      "Transform3D": {}
    },
    {
      "uuid": "76c65efc-ddd8-4d20-9cfa-bf218a03b747",
      "parent": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "Foot",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 22.7, "y": 0.6, "z": 5.6 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Outside.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.1, "z": -1.1 } }
    },
    {
      "uuid": "d022017e-c927-4a7e-9f9a-ee3f973d3b66",
      "parent": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "Floor of the terrace",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 17.9, "y": 0.1, "z": 3.6 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Oak boards.mat3d}}" },
      "Transform3D": { "position": { "x": 2.27, "y": 9.45, "z": -1.9 } }
    },
    {
      "uuid": "cc8789cf-929c-49fd-977e-443144e95650",
      "parent": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "Edge of the roof",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 22.7, "y": 0.24, "z": 0.1 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Outside.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 9.47, "z": -0.22 } }
    },
    {
      "uuid": "fd1b6159-6a79-4495-9631-0a111a99ba7d",
      "parent": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "Deck",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Deck.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Boards", "material": "{{Asset:Assets/Materials/Land/Wet boards.mat3d}}" }, { "surface": "Beams", "material": "{{Asset:Assets/Materials/Land/Wet boards.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "342c12cc-2000-44db-bb1b-cfb3c2effdd6",
      "parent": "792fbfd7-c05f-40f6-abf1-2ecf93201477",
      "name": "Railing",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Railing.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 9.55, "z": -0.3 } }
    }
  ]
}
