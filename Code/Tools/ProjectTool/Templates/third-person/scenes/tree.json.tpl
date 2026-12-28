{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "a8b661a9-054e-4d90-a1b9-74f6a4db5d1f",
      "name": "Tree",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tree.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Bark", "material": "{{Asset:Assets/Materials/Bark.mat3d}}" }, { "surface": "Leaves", "material": "{{Asset:Assets/Materials/Leaves.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.24, "height": 2.4, "offset": { "x": 0.05, "y": 1.2, "z": 0 }, "collision_layer": 4 }
    }
  ]
}
