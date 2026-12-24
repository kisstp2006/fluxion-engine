{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d24a0222-f6ff-4f58-a68b-742c4f09d943",
      "name": "Switch",
      "Transform3D": {},
      "Collider3D": { "extents": { "x": 0.08, "y": 0.1, "z": 0.03 } },
      "scripts": [
        { "type": "{{Namespace}}.Usable", "Text": "Flip the switch" },
        { "type": "{{Namespace}}.LightSwitch", "Rocker": "a3ab3cdf-024c-40f6-acaa-4cb5bdbf8576", "ClickSound": "85cdba03-40b3-4105-ab83-22535d83d9dd" }
      ],
      "connections": [ { "on": "Usable.Used", "call": "{{Namespace}}.LightSwitch.Flip" } ]
    },
    {
      "uuid": "e5827608-1a33-4ec8-a04b-28f4e7fc393d",
      "parent": "d24a0222-f6ff-4f58-a68b-742c4f09d943",
      "name": "Plate",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.006 } },
      "Material3D": { "material": "{{Asset:Assets/Ivory.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.085, "y": 0.13, "z": 0.012 } }
    },
    {
      "uuid": "a3ab3cdf-024c-40f6-acaa-4cb5bdbf8576",
      "parent": "d24a0222-f6ff-4f58-a68b-742c4f09d943",
      "name": "Rocker",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.014 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.034, "y": 0.062, "z": 0.016 } }
    },
    {
      "uuid": "85cdba03-40b3-4105-ab83-22535d83d9dd",
      "parent": "d24a0222-f6ff-4f58-a68b-742c4f09d943",
      "name": "Click",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.02 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Switch.wav}}", "volume_db": -6 },
      "AudioSpatial3D": { "unit_size": 2 }
    }
  ]
}
