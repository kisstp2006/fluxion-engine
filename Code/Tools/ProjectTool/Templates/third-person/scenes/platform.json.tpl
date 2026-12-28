{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "bdd56acc-1c8b-4fbd-90ef-e6c640541fc8",
      "name": "Platform",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Raft.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Teal", "material": "{{Asset:Assets/Materials/Teal.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Glow", "material": "{{Asset:Assets/Materials/Glow.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 1.4, "y": 0.185, "z": 1.4 }, "offset": { "x": 0, "y": -0.185, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Shuttle" } ]
    }
  ]
}
