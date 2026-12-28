{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "10bdb99b-b66e-4a13-b064-ada00d4f8725",
      "name": "Lane",
      "Transform3D": {}
    },
    {
      "uuid": "520726dd-39eb-49b9-be2f-2bc28d47844d",
      "parent": "10bdb99b-b66e-4a13-b064-ada00d4f8725",
      "name": "Name",
      "Label3D": { "text": "THEME", "size": 96, "pixel_size": 0.0031, "color": { "r": 1.7, "g": 1.6, "b": 1.42, "a": 1 } },
      "Transform3D": { "position": { "x": 0, "y": 0.012, "z": 6.65 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "e5772e3d-68df-4012-a8ad-c9ac1560c133",
      "parent": "10bdb99b-b66e-4a13-b064-ada00d4f8725",
      "name": "Line to the stands",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 0.012, "z": 10.9 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.004, "z": 0.85 } }
    },
    {
      "uuid": "79d6efb5-84f4-478a-a902-64f43bd185e8",
      "parent": "10bdb99b-b66e-4a13-b064-ada00d4f8725",
      "name": "Line from the front",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 0.012, "z": 12 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.004, "z": 13.1 } }
    }
  ]
}
