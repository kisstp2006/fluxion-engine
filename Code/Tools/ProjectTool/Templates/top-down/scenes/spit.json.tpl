{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "19c90fd0-78af-4290-b7f0-54614ec19ff0",
      "name": "Drop of spit",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 0.545, "g": 1, "b": 0.227, "a": 0.8 }, "width": 90, "height": 90, "layer": 3, "blend": "additive" },
      "scripts": [
        { "type": "{{Namespace}}.Shot", "Speed": 5.6, "FlyTime": 3, "StoppedBy": 3 },
        { "type": "{{Namespace}}.Glow", "Color": { "R": 0.545, "G": 1, "B": 0.227, "A": 1 }, "Strength": 0.6, "Reach": 1.5 }
      ]
    },
    {
      "uuid": "b1b663e2-7fa2-44d3-aa82-b5d3adf4810d",
      "parent": "19c90fd0-78af-4290-b7f0-54614ec19ff0",
      "name": "Spark",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Spark.png}}", "tint": { "r": 0.847, "g": 1, "b": 0.604, "a": 1 }, "width": 60, "height": 30, "layer": 3, "order": 1 }
    }
  ]
}
