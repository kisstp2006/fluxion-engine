{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Land",
      "Transform3D": {}
    },
    {
      "uuid": "795cd197-7f7c-48bf-8fe5-e06469402146",
      "parent": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Ground",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Land.glb}}#mesh/0", "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Land/Meadow.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "38da1f39-9dfc-4408-8310-8b74f16f3590",
      "parent": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Ground for the light",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "size": { "x": 160, "y": 0.4, "z": 76 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Land/Meadow.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.6, "z": -36 } }
    },
    {
      "uuid": "d4b9464a-02f8-464d-af34-72c2838fd24a",
      "parent": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Forest",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Forest.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Trunk", "material": "{{Asset:Assets/Materials/Stuff/Bark.mat3d}}" }, { "surface": "Needles", "material": "{{Asset:Assets/Materials/Stuff/Foliage.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "8b23d06d-dc80-4569-8f19-f54c4bbbfd41",
      "parent": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Reeds",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Reeds.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Reed", "material": "{{Asset:Assets/Materials/Stuff/Reed.mat3d}}" }, { "surface": "Cattail", "material": "{{Asset:Assets/Materials/Stuff/Bark.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "713d01ad-b17f-4787-a01a-0b2d291db550",
      "parent": "3d0ef9e3-be75-4975-b22f-0359d6df13bc",
      "name": "Lake",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 900, "y": 1, "z": 500 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Land/Lake.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 220 } }
    }
  ]
}
