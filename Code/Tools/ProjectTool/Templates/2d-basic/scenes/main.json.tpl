{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "75e929df-9d11-4aee-9cfe-6c616613bb5a",
      "name": "Background",
      "Background2D": { "color": { "r": 0.08235294, "g": 0.10196079, "b": 0.14117648, "a": 1 } }
    },
    {
      "uuid": "a3f92cfd-4280-4908-97c9-11852b4c3c5d",
      "name": "Camera",
      "Camera2D": { "fit_width": 960, "fit_height": 540 },
      "Transform2D": { "x": 480, "y": 270 }
    },
    {
      "uuid": "968343fb-728b-47b9-afe5-098b10e767c7",
      "name": "Square",
      "groups": ["player"],
      "scripts": [ { "type": "{{Namespace}}.Mover", "Camera": "a3f92cfd-4280-4908-97c9-11852b4c3c5d" } ],
      "Sprite": { "width": 56, "height": 56 },
      "Transform2D": { "x": 480, "y": 270 }
    },
    {
      "uuid": "4b8e2f0a-6c1d-4f3b-8a57-92d3c0e1b7a4",
      "name": "Game",
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    }
  ]
}
