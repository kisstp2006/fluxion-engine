{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "53f1a02c-e961-4750-ac93-301da0ae81b6",
      "name": "Beetle",
      "Transform2D": { "interpolate": true },
      "scripts": [
        { "type": "{{Namespace}}.Body", "Size": [1.05, 0.72] },
        { "type": "{{Namespace}}.Touch", "Middle": [0, -0.36], "Size": [0.95, 0.7] },
        { "type": "{{Namespace}}.Walker", "Picture": "759e2496-456c-4277-b07a-f774f1424d63" }
      ],
      "connections": [
        { "on": "Walker.Squashed", "to": "f36c6e40-d50d-4886-adef-f2aed1fbc331", "call": "AudioPlayer.Play" },
        { "on": "Walker.Squashed", "to": "759e2496-456c-4277-b07a-f774f1424d63", "call": "{{Namespace}}.Squash.Press", "with": { "strength": 1 } }
      ]
    },
    {
      "uuid": "759e2496-456c-4277-b07a-f774f1424d63",
      "parent": "53f1a02c-e961-4750-ac93-301da0ae81b6",
      "name": "Picture",
      "Transform2D": { "y": 5 },
      "Sprite": { "layer": 3 },
      "AnimatedSprite2D": { "sprite_frames": "{{Asset:Assets/Beetle.frames}}", "autoplay": 0 },
      "scripts": [
        { "type": "{{Namespace}}.Squash", "Most": 0.35 }
      ]
    },
    {
      "uuid": "f36c6e40-d50d-4886-adef-f2aed1fbc331",
      "parent": "53f1a02c-e961-4750-ac93-301da0ae81b6",
      "name": "Sound",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Squash.wav}}", "volume_db": -4 }
    }
  ]
}
