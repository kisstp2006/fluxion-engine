{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "4755d5c8-e48f-4e50-8043-d7b279805a7e",
      "name": "Cube",
      "Material3D": { "material": "{{Asset:Assets/White.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": {}
    },
    {
      "uuid": "57cf3401-1abd-49d1-a9c3-bd59578c01c9",
      "name": "Floor",
      "Material3D": { "material": "{{Asset:Assets/Slate.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 24, "y": 1, "z": 24 } },
      "Transform3D": { "position": { "x": 0, "y": -0.5, "z": 0 } }
    },
    {
      "uuid": "2ce5dd3d-7454-416c-8e3d-4d78dd9595eb",
      "name": "Sky",
      "Environment": { "ambient_intensity": 3500, "tonemap": "neutral" },
      "World3D": { "background": { "x": 0.025, "y": 0.03, "z": 0.045, "w": 1 } }
    },
    {
      "uuid": "905e7130-7eca-4f23-a984-99dda51acc39",
      "name": "Sun",
      "DirectionalLight3D": { "illuminance": 32000, "angular_size": 0.15 },
      "Shadow3D": { "cascades": 1, "max_distance": 10 },
      "Transform3D": { "position": { "x": -4, "y": 8, "z": 5 }, "rotation": { "x": -0.4086679, "y": -0.2983547, "z": -0.14335296, "w": 0.8505439 } }
    },
    {
      "uuid": "18aaf474-6ae9-4ab4-a2c2-5b1c362ff456",
      "name": "Camera",
      "scripts": [ { "type": "{{Namespace}}.OrbitCamera", "Around": "4755d5c8-e48f-4e50-8043-d7b279805a7e" } ],
      "Camera3D": { "projection": "orthographic", "size": 2.8, "far": 20, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 13, "local": false },
      "Transform3D": {
        "position": { "x": 2.6526842, "y": 2.0388024, "z": 3.7157173 },
        "rotation": { "x": -0.19852336, "y": 0.29835677, "z": 0.06359249, "w": 0.9314117 }
      }
    },
    {
      "uuid": "c7d1a6e3-5b0f-4e92-a1c8-3f60b9d2e745",
      "name": "Game",
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    }
  ]
}
