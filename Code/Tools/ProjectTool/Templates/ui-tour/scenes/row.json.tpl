{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "8dee9272-dda8-4895-b6dd-eae3d4d14a77", "name": "Row",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Row" },
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal" },
      "Label": { "text": "Something", "vertical_alignment": "center" }
    },
    { "uuid": "7d5ec08f-2c48-4187-94b1-21621940453b", "parent": "8dee9272-dda8-4895-b6dd-eae3d4d14a77", "name": "Space", "Control": { "width": { "mode": "grow" } } },
    {
      "uuid": "c61d58ea-c45a-4f74-8b09-654bea8a1d41", "parent": "8dee9272-dda8-4895-b6dd-eae3d4d14a77", "name": "Remove",
      "Control": {},
      "Button": { "text": "Remove" },
      "connections": [ { "on": "Button.Pressed", "to": "8dee9272-dda8-4895-b6dd-eae3d4d14a77", "call": "Entity.Despawn" } ]
    }
  ]
}
