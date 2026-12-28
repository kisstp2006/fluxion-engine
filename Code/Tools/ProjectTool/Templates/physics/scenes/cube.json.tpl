{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "1b8e7d55-9899-439c-8fa9-7b5a40004ae8",
      "name": "Cube",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cube.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.2, "y": 0.2, "z": 0.2 }, "friction": 0.6, "density": 250 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -6 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
