{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "6c67be6b-106a-4e4a-bc91-b4d916db51dc",
      "name": "Pillar",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pillar.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 0.14, "height": 0.5, "friction": 0.7, "density": 500 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
