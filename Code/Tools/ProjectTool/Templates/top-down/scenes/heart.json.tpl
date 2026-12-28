{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "47176daf-35e5-4584-aba3-9b1b13cde24b",
      "name": "Heart",
      "Transform2D": {},
      "scripts": [
        { "type": "{{Namespace}}.Pickup", "Picture": "2ce94250-b0f3-4f55-8271-0c2d5e06c6b2", "Hearts": 1 },
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.361, "B": 0.576, "A": 1 }, "Strength": 0.8, "Reach": 1.8 }
      ]
    },
    {
      "uuid": "c42f2218-31c6-4782-a07a-fd4d72a64db8",
      "parent": "47176daf-35e5-4584-aba3-9b1b13cde24b",
      "name": "Shadow",
      "Transform2D": { "y": 22 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.45 }, "width": 50, "height": 26, "layer": -6 }
    },
    {
      "uuid": "2ce94250-b0f3-4f55-8271-0c2d5e06c6b2",
      "parent": "47176daf-35e5-4584-aba3-9b1b13cde24b",
      "name": "Picture",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Heart.png}}", "layer": 3 }
    },
    {
      "uuid": "b0069300-4467-4891-83dc-f7bd87fc704e",
      "parent": "2ce94250-b0f3-4f55-8271-0c2d5e06c6b2",
      "name": "Halo",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.361, "b": 0.576, "a": 0.55 }, "width": 150, "height": 150, "layer": 3, "order": -1, "blend": "additive" }
    }
  ]
}
