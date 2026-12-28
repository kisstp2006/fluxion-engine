{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "0621f7b7-2381-48ea-8205-95797b3bc8c1",
      "name": "Domino",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Domino.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.13, "y": 0.25, "z": 0.035 }, "friction": 0.5, "density": 500 },
      "scripts": [ { "type": "{{Namespace}}.Knocks", "Loudest": 1.2 } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Click.wav}}", "volume_db": -9 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
