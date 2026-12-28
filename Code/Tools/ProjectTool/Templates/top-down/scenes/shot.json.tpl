{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "a4671b0e-8a52-42c3-8b5b-8ad2e273f0d7",
      "name": "Shot",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.824, "b": 0.235, "a": 0.8 }, "width": 78, "height": 78, "layer": 3, "blend": "additive" },
      "scripts": [
        { "type": "{{Namespace}}.Shot", "Speed": 17, "FlyTime": 0.75, "StoppedBy": 5 },
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.824, "B": 0.235, "A": 1 }, "Strength": 0.7, "Reach": 1.5 }
      ]
    },
    {
      "uuid": "00c249b4-be6d-4f5f-91a0-df8a084d74ed",
      "parent": "a4671b0e-8a52-42c3-8b5b-8ad2e273f0d7",
      "name": "Spark",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Spark.png}}", "tint": { "r": 1, "g": 0.965, "b": 0.69, "a": 1 }, "width": 52, "height": 26, "layer": 3, "order": 1 }
    }
  ]
}
