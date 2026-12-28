{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "24159124-d7a3-4bd0-98af-1ec2b12db16b",
      "name": "Spring board",
      "Transform2D": {},
      "Sprite": { "layer": 1 },
      "AnimatedSprite2D": { "sprite_frames": "{{Asset:Assets/Spring.frames}}", "autoplay": 0 },
      "scripts": [
        { "type": "{{Namespace}}.Touch", "Middle": [0, -0.35], "Size": [0.9, 0.35] },
        { "type": "{{Namespace}}.SpringBoard" }
      ],
      "connections": [
        { "on": "SpringBoard.Sprung", "to": "4ee5fc2d-ac18-46dd-b995-1cd438c0ed1c", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "4ee5fc2d-ac18-46dd-b995-1cd438c0ed1c",
      "parent": "24159124-d7a3-4bd0-98af-1ec2b12db16b",
      "name": "Sound",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Spring.wav}}", "volume_db": -5 }
    }
  ]
}
