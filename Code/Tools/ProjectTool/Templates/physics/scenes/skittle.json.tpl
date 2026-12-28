{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "bc11ec02-7470-4a44-a408-46260ed2b982",
      "name": "Skittle",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Skittle.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.4 },
      "Collider3D": { "shape": "cylinder", "radius": 0.085, "height": 0.56, "friction": 0.5, "density": 300 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -7, "pitch": 1.3 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
