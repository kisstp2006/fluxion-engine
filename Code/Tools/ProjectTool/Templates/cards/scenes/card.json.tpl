{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10001",
      "name": "Card",
      "Control": { "width": { "mode": "fixed", "value": 124 }, "height": { "mode": "fixed", "value": 156 }, "type_variation": "Card" },
      "Button": {},
      "Focus": {},
      "MouseCursor": { "shape": "pointing_hand" },
      "CenterContainer": {},
      "scripts": [{ "type": "{{Namespace}}.Card", "Picture": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10002" }],
      "connections": [
        { "on": "Button.Pressed", "call": "{{Namespace}}.Card.Choose" },
        { "on": "Card.Turned", "to": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10003", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10002",
      "parent": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10001",
      "name": "Picture",
      "Control": { "width": { "mode": "fixed", "value": 112 }, "height": { "mode": "fixed", "value": 144 }, "mouse_filter": "ignore" },
      "TextureRect": { "texture": "{{Asset:Assets/Cards.png}}", "region": { "u0": 0.6, "v0": 0.5, "u1": 0.8, "v1": 1 } }
    },
    {
      "uuid": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10003",
      "parent": "6a0f7c52-1f0e-4a5b-9d2e-0c4be7a10001",
      "name": "Turning",
      "AudioPlayer": { "clip": "{{Asset:Assets/Turn.wav}}" }
    }
  ]
}
