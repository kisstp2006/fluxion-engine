{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "97e4f4f8-952b-4434-bbee-b82d17345b0b",
      "name": "Wheel",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Wheel.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Rubber", "material": "{{Asset:Assets/Materials/Rubber.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "shape": "convex", "mesh": "{{Asset:Assets/Forms/Wheel wall.glb}}#mesh/0", "friction": 1, "density": 380 }
    }
  ]
}
