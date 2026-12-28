{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "c341b09d-bc91-4bde-952c-9cef8f9f1e65",
      "name": "Door",
      "Transform2D": {},
      "Sprite": { "layer": 1 },
      "AnimatedSprite2D": { "sprite_frames": "{{Asset:Assets/Door.frames}}", "autoplay": 0 },
      "scripts": [
        { "type": "{{Namespace}}.Touch", "Middle": [0, -1], "Size": [0.5, 2] },
        { "type": "{{Namespace}}.Door" }
      ],
      "connections": [
        { "on": "Touch.Touched", "to": "c341b09d-bc91-4bde-952c-9cef8f9f1e65", "call": "{{Namespace}}.Door.Open" },
        { "on": "Door.Reached", "to": "c09eef62-f9db-48f7-8094-e909347d05e9", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "c09eef62-f9db-48f7-8094-e909347d05e9",
      "parent": "c341b09d-bc91-4bde-952c-9cef8f9f1e65",
      "name": "Sound",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Door.wav}}", "volume_db": -4 }
    }
  ]
}
