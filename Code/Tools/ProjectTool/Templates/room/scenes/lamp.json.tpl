{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Lamp",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Lamp", "Glow": "b1516493-034c-42b1-ae81-982449609fbc" } ]
    },
    {
      "uuid": "400077aa-430e-428f-a2f4-ba7e5e079c8b",
      "parent": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Cord",
      "Transform3D": { "position": { "x": 0, "y": 0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.006, "height": 0.9 }
    },
    {
      "uuid": "d91989cb-f179-491f-a948-0c671dfddb04",
      "parent": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Cap",
      "Transform3D": { "position": { "x": 0, "y": 0.13, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.035, "height": 0.07 }
    },
    {
      "uuid": "5f95edc7-8cc0-4326-a2be-4dbba0b7ad62",
      "parent": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Shade",
      "Transform3D": {},
      "Material3D": { "material": "{{Asset:Assets/Enamel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.24, "height": 0.24, "segments": 48 }
    },
    {
      "uuid": "8fc67d4b-4320-495c-a61c-514da1338f64",
      "parent": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Bulb",
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Bulb.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.045 }
    },
    {
      "uuid": "b1516493-034c-42b1-ae81-982449609fbc",
      "parent": "aafea24a-c85d-4231-a324-ad667f1276c7",
      "name": "Glow",
      "Transform3D": {}
    },
    {
      "uuid": "217e185c-f992-4b5e-ab93-c7f82f8f16d5",
      "parent": "b1516493-034c-42b1-ae81-982449609fbc",
      "name": "Lit bulb",
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/BulbLit.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.047 }
    },
    {
      "uuid": "8c1a78cc-e54e-424d-a980-7f3f3386040d",
      "parent": "b1516493-034c-42b1-ae81-982449609fbc",
      "name": "Light",
      "Transform3D": { "position": { "x": 0, "y": -0.16, "z": 0 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "SpotLight3D": { "color": { "r": 1, "g": 0.85, "b": 0.66, "a": 1 }, "intensity": 3200, "range": 8, "radius": 0.05, "angle": 1.2, "blend": 0.7 },
      "Shadow3D": {}
    }
  ]
}
