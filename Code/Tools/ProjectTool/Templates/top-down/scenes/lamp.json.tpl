{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "c924b295-c848-4da2-aa1f-9cfe35d12bbd",
      "name": "Lamp",
      "Transform2D": {},
      "Collider2D": { "shape": "circle", "radius": 15 },
      "Sprite": { "texture": "{{Asset:Assets/Lamp.png}}", "region": { "v0": 0.5, "v1": 1 }, "pivot_y": 0.6429, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.718, "B": 0.396, "A": 1 }, "Strength": 0.95, "Reach": 5.6, "StandsStill": true },
        { "type": "{{Namespace}}.Depth", "StandsStill": true }
      ]
    },
    {
      "uuid": "7a9e1bf5-a355-46c1-9a1b-6b8277d3647e",
      "parent": "c924b295-c848-4da2-aa1f-9cfe35d12bbd",
      "name": "Shadow",
      "Transform2D": { "x": 4, "y": 4 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.5 }, "width": 52, "height": 44, "layer": -6 }
    },
    {
      "uuid": "109d660d-27de-4519-99bd-a9b469b50141",
      "parent": "c924b295-c848-4da2-aa1f-9cfe35d12bbd",
      "name": "Head",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Lamp.png}}", "region": { "v0": 0, "v1": 0.5 }, "pivot_y": 1.6429, "layer": 2 }
    },
    {
      "uuid": "6fd930ff-e1b1-420e-8a2b-158a6dfce21f",
      "parent": "c924b295-c848-4da2-aa1f-9cfe35d12bbd",
      "name": "Halo",
      "Transform2D": { "y": -56 },
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.659, "b": 0.314, "a": 0.5 }, "width": 260, "height": 260, "layer": 3, "blend": "additive" }
    }
  ]
}
