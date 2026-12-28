{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "fa289e68-3ee2-48e4-a6cf-cd0edb4db8cf",
      "name": "Candle",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Candle.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wax", "material": "{{Asset:Assets/Materials/Stuff/Wax.mat3d}}" }, { "surface": "Wick", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "9d6aaa4a-879c-44cd-b6e7-f607b88ded22",
      "parent": "fa289e68-3ee2-48e4-a6cf-cd0edb4db8cf",
      "name": "Flame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Flame.mat3d}}" },
      "Transform3D": { "position": { "x": 0.004, "y": 0.197, "z": 0 } }
    }
  ]
}
