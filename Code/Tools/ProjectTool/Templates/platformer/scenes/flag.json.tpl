{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "1fcd1ccf-c0ea-4d95-8174-71307a918562",
      "name": "Flag",
      "Transform2D": {},
      "Sprite": { "layer": 1 },
      "AnimatedSprite2D": { "sprite_frames": "{{Asset:Assets/Flag.frames}}", "autoplay": 0 },
      "scripts": [
        { "type": "{{Namespace}}.Touch", "Middle": [0, -3], "Size": [1.2, 6] },
        { "type": "{{Namespace}}.Flag" }
      ],
      "connections": [
        { "on": "Touch.Touched", "to": "1fcd1ccf-c0ea-4d95-8174-71307a918562", "call": "{{Namespace}}.Flag.Raise" },
        { "on": "Flag.Raised", "to": "28069bd8-eed7-4b52-8bbc-06397c834518", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "28069bd8-eed7-4b52-8bbc-06397c834518",
      "parent": "1fcd1ccf-c0ea-4d95-8174-71307a918562",
      "name": "Sound",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Flag.wav}}", "volume_db": -6 }
    }
  ]
}
