{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "06544707-593d-4d68-875c-2741e3b1370f",
      "name": "Stand",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Form.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Foot", "material": "{{Asset:Assets/Foot.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Stand" } ]
    },
    {
      "uuid": "33809089-b0d4-479e-bb59-3835bd3e195f",
      "parent": "06544707-593d-4d68-875c-2741e3b1370f",
      "name": "Plaque",
      "Label3D": { "text": "Name", "size": 56, "pixel_size": 0.0021, "color": { "r": 0.9, "g": 0.87, "b": 0.8, "a": 1 } },
      "Transform3D": { "position": { "x": 0, "y": 0.075, "z": 0.64 }, "rotation": { "x": -0.22311, "y": 0.00000, "z": 0.00000, "w": 0.97479 } }
    }
  ]
}
