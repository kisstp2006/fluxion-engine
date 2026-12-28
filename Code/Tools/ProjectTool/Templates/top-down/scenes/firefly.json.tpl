{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "527f4f64-d866-4006-8521-7338adacef63",
      "name": "Firefly",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.941, "b": 0.784, "a": 1 }, "width": 22, "height": 22, "layer": 3, "blend": "additive" },
      "scripts": [
        { "type": "{{Namespace}}.Firefly" },
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.886, "B": 0.627, "A": 1 }, "Strength": 0.4, "Reach": 1.4 }
      ]
    }
  ]
}
