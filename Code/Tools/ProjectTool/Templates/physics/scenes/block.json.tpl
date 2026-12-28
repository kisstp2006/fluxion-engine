{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "30a6103e-6a19-4810-beb9-238602f216d5",
      "name": "Block",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Block.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.2, "y": 0.13, "z": 0.23 }, "density": 300 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -7 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
