{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "e5e8b240-8576-49bb-a6d6-0409a90e8b85",
      "name": "Spring",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Foot.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Stone.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.66, "height": 0.9, "offset": { "x": 0, "y": 0.35, "z": 0 }, "collision_layer": 4 },
      "scripts": [ { "type": "{{Namespace}}.SpringPad", "Coil": "6be023d5-6dd3-4f4b-aeda-9db0b93cb037", "Cushion": "dcc20fbd-2516-44be-b453-5acda51c7738" } ],
      "connections": [ { "on": "SpringPad.Sprung", "to": "8aaec41e-7b36-4ad8-a7f7-4871cdc4aa2a", "call": "AudioPlayer.Play" } ]
    },
    {
      "uuid": "6be023d5-6dd3-4f4b-aeda-9db0b93cb037",
      "parent": "e5e8b240-8576-49bb-a6d6-0409a90e8b85",
      "name": "Coil",
      "Transform3D": { "position": { "x": 0, "y": 0.16, "z": 0 }, "scale": { "x": 1, "y": 0.42, "z": 1 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Coil.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Metal", "material": "{{Asset:Assets/Materials/Metal.mat3d}}" } ] }
    },
    {
      "uuid": "dcc20fbd-2516-44be-b453-5acda51c7738",
      "parent": "e5e8b240-8576-49bb-a6d6-0409a90e8b85",
      "name": "Cushion",
      "Transform3D": { "position": { "x": 0, "y": 0.56, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cushion.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "9b97f5d3-f321-42ac-976d-e6b04e9e1926",
      "parent": "e5e8b240-8576-49bb-a6d6-0409a90e8b85",
      "name": "Space over it",
      "Transform3D": { "position": { "x": 0, "y": 0.95, "z": 0 } },
      "Area3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 0.6, "height": 0.3, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "connections": [ { "on": "Area3D.BodyEntered", "to": "e5e8b240-8576-49bb-a6d6-0409a90e8b85", "call": "{{Namespace}}.SpringPad.Push", "with": { "body": { "from": "Body" } } } ]
    },
    {
      "uuid": "8aaec41e-7b36-4ad8-a7f7-4871cdc4aa2a",
      "parent": "e5e8b240-8576-49bb-a6d6-0409a90e8b85",
      "name": "Sound",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Spring.wav}}", "volume_db": -5 }
    }
  ]
}
