{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "4dd4634b-6cf4-4da9-a08b-57091af4ab56",
      "name": "Half brick",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Half brick.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.125, "y": 0.125, "z": 0.125 }, "friction": 0.6, "density": 260 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -10 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
