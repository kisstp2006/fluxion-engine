{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "171d54bb-8b4e-4e4f-a2ea-456fa6b3628a",
      "name": "Link",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Link.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Iron.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 1, "linear_damp": 0.4 },
      "Collider3D": { "shape": "capsule", "radius": 0.035, "height": 0.24, "density": 4800 }
    }
  ]
}
