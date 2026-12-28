{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "0262f4e0-2c68-465d-aa09-0d739ed15339",
      "name": "Brick",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Brick.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.25, "y": 0.125, "z": 0.125 }, "friction": 0.6, "density": 260 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -9 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
