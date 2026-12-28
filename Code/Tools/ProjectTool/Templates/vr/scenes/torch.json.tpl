{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "df23a8e2-d6d7-41ca-bec7-fa98e1b2493f",
      "name": "Torch",
      "Transform3D": { "interpolate": true },
      "Collider3D": { "extents": { "x": 0.032, "y": 0.032, "z": 0.105 }, "density": 400, "collision_layer": 2, "collision_mask": 3 },
      "RigidBody3D": { "angular_damp": 1.5 },
      "XrGrabbable3D": {},
      "scripts": [ { "type": "{{Namespace}}.Torch", "Glow": "0dadfd24-f529-4148-8f9a-206a32fe86b6" } ],
      "connections": [
        { "on": "XrGrabbable3D.Grabbed", "call": "{{Namespace}}.Torch.PickUp", "with": { "hand": { "from": "Controller" } } },
        { "on": "XrGrabbable3D.Released", "call": "{{Namespace}}.Torch.LetGo" }
      ]
    },
    {
      "uuid": "dc589d32-e2f6-4490-bcf6-84bee776bb1b",
      "parent": "df23a8e2-d6d7-41ca-bec7-fa98e1b2493f",
      "name": "Handle",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.03 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Things.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.02, "height": 0.15 }
    },
    {
      "uuid": "866647fb-43c4-49f7-8dec-4e5f513f5d76",
      "parent": "df23a8e2-d6d7-41ca-bec7-fa98e1b2493f",
      "name": "Head",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.075 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.032, "height": 0.06 }
    },
    {
      "uuid": "f6ef95a6-f58c-4cde-a20d-67d2befd2026",
      "parent": "df23a8e2-d6d7-41ca-bec7-fa98e1b2493f",
      "name": "Glass",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.1055 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.026, "height": 0.004 }
    },
    {
      "uuid": "0dadfd24-f529-4148-8f9a-206a32fe86b6",
      "parent": "df23a8e2-d6d7-41ca-bec7-fa98e1b2493f",
      "name": "Glow",
      "enabled": false,
      "Transform3D": {}
    },
    {
      "uuid": "f8c1184c-1b4e-4e2f-b2bb-9478f7b41223",
      "parent": "0dadfd24-f529-4148-8f9a-206a32fe86b6",
      "name": "Lit glass",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.1065 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Light.mat3d}}" },
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.027, "height": 0.004 }
    },
    {
      "uuid": "26463f3e-4b2c-477c-81aa-553db79cdaa7",
      "parent": "0dadfd24-f529-4148-8f9a-206a32fe86b6",
      "name": "Beam",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.11 } },
      "SpotLight3D": { "color": { "r": 1, "g": 0.93, "b": 0.8, "a": 1 }, "unit": "candela", "intensity": 60000, "range": 15, "angle": 0.38, "blend": 0.6, "fast_moving": true },
      "Shadow3D": {}
    }
  ]
}
