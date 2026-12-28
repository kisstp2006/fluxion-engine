{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "a76ab79b-7d98-429a-8e61-d8ab6bc6fcf5",
      "name": "Plate",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Plate.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.7, "y": 0.05, "z": 0.7 }, "friction": 0.7, "density": 300 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Heavy.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
