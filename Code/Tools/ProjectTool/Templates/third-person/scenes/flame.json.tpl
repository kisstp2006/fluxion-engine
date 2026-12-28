{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "f85c07fb-3edb-47ba-8580-ca26de20ed41",
      "name": "Flame",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Flame.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Flame", "material": "{{Asset:Assets/Materials/Flame.mat3d}}" } ] },
      "PointLight3D": { "color": { "r": 1, "g": 0.6, "b": 0.26, "a": 1 }, "intensity": 16000, "range": 8, "radius": 0.1 },
      "scripts": [ { "type": "{{Namespace}}.Flame" } ]
    },
    {
      "uuid": "e0be490c-98d4-4b35-bd30-cafdc298b9be",
      "parent": "f85c07fb-3edb-47ba-8580-ca26de20ed41",
      "name": "Halo",
      "Transform3D": {},
      "Sprite3D": { "picture": "{{Asset:Assets/Halo.png}}", "pixel_size": 0.014, "billboard": "enabled", "blend": "additive", "tint": { "r": 1, "g": 0.6, "b": 0.25, "a": 0.4 } }
    }
  ]
}
