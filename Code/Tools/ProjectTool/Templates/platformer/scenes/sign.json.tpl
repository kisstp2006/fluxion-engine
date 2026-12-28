{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "79e67504-2913-4b7c-a07f-e39cf1be7c08",
      "name": "Sign",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Sign.png}}", "pivot_y": 0.98, "layer": -1 },
      "scripts": [
        { "type": "{{Namespace}}.Sign", "Text": "b8332cae-74d5-4e43-ab89-2eff1f20cb5f" }
      ]
    },
    {
      "uuid": "b8332cae-74d5-4e43-ab89-2eff1f20cb5f",
      "parent": "79e67504-2913-4b7c-a07f-e39cf1be7c08",
      "name": "Text",
      "Transform2D": { "x": 0, "y": -190 },
      "Text2D": { "size": 34, "alignment": "center", "line_spacing": 1.3, "color": { "r": 0.3, "g": 0.13, "b": 0.2, "a": 1 }, "layer": -1, "order": 1 }
    }
  ]
}
