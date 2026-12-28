{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "e4ded811-6f76-4850-bf8e-a3b289ab6fb0",
      "name": "Hatch",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Hatch.png}}", "layer": -8, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [{ "type": "{{Namespace}}.Hatch", "Lid": "fed00d14-017f-4c07-a7a6-aab86b028f6c", "Warning": "16f4a246-a885-4048-8b78-7dadaba08d9a" }]
    },
    {
      "uuid": "fed00d14-017f-4c07-a7a6-aab86b028f6c",
      "parent": "e4ded811-6f76-4850-bf8e-a3b289ab6fb0",
      "name": "Lid",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Lid.png}}", "layer": -8, "order": 1, "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "16f4a246-a885-4048-8b78-7dadaba08d9a",
      "parent": "e4ded811-6f76-4850-bf8e-a3b289ab6fb0",
      "name": "Warning",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Halo.png}}", "tint": { "r": 1, "g": 0.231, "b": 0.188, "a": 0.75 }, "width": 250, "height": 250, "layer": 3, "blend": "additive" },
      "scripts": [
        { "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.231, "B": 0.188, "A": 1 }, "Strength": 1.6, "Reach": 2.6 },
        { "type": "{{Namespace}}.Pulse" }
      ]
    },
    {
      "uuid": "bb0194a7-fa08-4a8e-a9ea-a027dfa2991f",
      "parent": "e4ded811-6f76-4850-bf8e-a3b289ab6fb0",
      "name": "Arrow",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Arrow.png}}", "tint": { "r": 1, "g": 0.416, "b": 0.333, "a": 1 }, "visible": false, "layer": 7 },
      "scripts": [{ "type": "{{Namespace}}.EdgeArrow" }]
    }
  ]
}
