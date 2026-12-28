{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "ce88a40e-9a91-456b-9f3f-385102dc131b",
      "name": "Coin",
      "Transform2D": {},
      "scripts": [
        { "type": "{{Namespace}}.Touch", "Size": [0.75, 0.75] },
        { "type": "{{Namespace}}.Coin", "Picture": "cb163f78-f06a-4131-990c-6064039833a1" }
      ],
      "connections": [
        { "on": "Touch.Touched", "to": "ce88a40e-9a91-456b-9f3f-385102dc131b", "call": "{{Namespace}}.Coin.Take" }
      ]
    },
    {
      "uuid": "cb163f78-f06a-4131-990c-6064039833a1",
      "parent": "ce88a40e-9a91-456b-9f3f-385102dc131b",
      "name": "Picture",
      "Transform2D": {},
      "Sprite": { "layer": 2 },
      "AnimatedSprite2D": { "sprite_frames": "{{Asset:Assets/Coin.frames}}", "autoplay": 0 }
    }
  ]
}
