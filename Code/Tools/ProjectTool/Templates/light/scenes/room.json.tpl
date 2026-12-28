{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Room",
      "Transform3D": {}
    },
    {
      "uuid": "1dd64ab9-594d-408d-8983-e8c78096e887",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Floor",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.5, "y": 0.2, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Oak boards.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": 0 } }
    },
    {
      "uuid": "1a37fe01-db68-4088-88e0-d7b949fa8d2b",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Ceiling",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.5, "y": 0.2, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 2.7, "z": 0 } }
    },
    {
      "uuid": "a053619a-6bdd-493b-855a-16e300b50c9c",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Left",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 2.6, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": -2.175, "y": 1.3, "z": 0 } }
    },
    {
      "uuid": "5aa367c2-b097-4638-9e7f-a1748851c456",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Right",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.15, "y": 2.6, "z": 3.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 2.175, "y": 1.3, "z": 0 } }
    },
    {
      "uuid": "36e0ba68-070c-4b14-822a-94bb9da39514",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Back",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.5, "y": 3, "z": 0.2 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 1.3, "z": -1.7 } }
    },
    {
      "uuid": "ddb5b7e4-5cd8-4f52-bb6e-95409de57096",
      "parent": "1e77e469-5aab-4816-a844-fd48aa694459",
      "name": "Frame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Frame.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Outside.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 1.6 } }
    }
  ]
}
