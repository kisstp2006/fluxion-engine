{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "313227ab-47df-4855-b56f-24355ff400ff",
      "name": "Bolt",
      "Transform2D": {},
      "scripts": [
        { "type": "{{Namespace}}.Pickup", "Picture": "b2bdf533-dea4-4269-8404-f76603604a95", "StrongTime": 8 },
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.89, "B": 0.353, "A": 1 }, "Strength": 0.8, "Reach": 1.8 }
      ]
    },
    {
      "uuid": "25e7b5f6-24a5-4ef0-8da2-31c59905608e",
      "parent": "313227ab-47df-4855-b56f-24355ff400ff",
      "name": "Shadow",
      "Transform2D": { "y": 22 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.45 }, "width": 50, "height": 26, "layer": -6 }
    },
    {
      "uuid": "b2bdf533-dea4-4269-8404-f76603604a95",
      "parent": "313227ab-47df-4855-b56f-24355ff400ff",
      "name": "Picture",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Bolt.png}}", "layer": 3 }
    },
    {
      "uuid": "2155418e-0c71-4b35-baf6-8f9b9eac0d96",
      "parent": "b2bdf533-dea4-4269-8404-f76603604a95",
      "name": "Halo",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.89, "b": 0.353, "a": 0.55 }, "width": 150, "height": 150, "layer": 3, "order": -1, "blend": "additive" }
    }
  ]
}
