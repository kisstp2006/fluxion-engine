{
  "fluxion_frames": 2,
  "animations": [
    {
      "name": "rest", "speed": 1,
      "frames": [
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [0, 0, 128, 112], "foot": [64, 104] }
      ]
    },
    {
      "name": "spring", "speed": 20, "loop": "none",
      "frames": [
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [128, 0, 128, 112], "foot": [64, 104] },
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [256, 0, 128, 112], "foot": [64, 104], "duration": 2 },
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [384, 0, 128, 112], "foot": [64, 104] },
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [256, 0, 128, 112], "foot": [64, 104] },
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [384, 0, 128, 112], "foot": [64, 104] },
        { "texture": "{{Asset:Assets/Spring.png}}", "region": [0, 0, 128, 112], "foot": [64, 104] }
      ]
    }
  ]
}
