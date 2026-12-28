{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "9de01444-bc63-43a8-8f1d-ca3d96e70233", "name": "Buttons",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 }
    },
    {
      "uuid": "46be6a16-9cc3-47dd-93f1-c88f744b40d9", "parent": "9de01444-bc63-43a8-8f1d-ca3d96e70233", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "e9d6515e-5ec3-4ff8-b552-11e7124484e0", "parent": "46be6a16-9cc3-47dd-93f1-c88f744b40d9", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Buttons" } },
    { "uuid": "dbd18598-485f-43bc-b928-cb1ca47963e6", "parent": "46be6a16-9cc3-47dd-93f1-c88f744b40d9", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/buttons.json" } },
    {
      "uuid": "5238e4ca-9e09-4836-98f6-dd7dbc71c7b8", "parent": "9de01444-bc63-43a8-8f1d-ca3d96e70233", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal", "separation": 40, "alignment_x": "center", "alignment_y": "center" }
    },
    {
      "uuid": "2e213ee7-bed8-42e2-a04c-044180660801", "parent": "5238e4ca-9e09-4836-98f6-dd7dbc71c7b8", "name": "Three buttons",
      "Control": { "width": { "mode": "fixed", "value": 220 } },
      "BoxContainer": { "separation": 12 }
    },
    {
      "uuid": "d9fca943-b5a6-4ee5-bcb9-66c45c6e3c73", "parent": "2e213ee7-bed8-42e2-a04c-044180660801", "name": "Show",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Primary" },
      "Button": { "text": "Show the picture" },
      "connections": [ { "on": "Button.Pressed", "to": "54f7d739-4aef-4acc-9b50-a9c1418755f4", "call": "Entity.SetEnabled", "with": { "value": true } } ]
    },
    {
      "uuid": "e4bd5e05-f092-460c-85b9-dde9cdc7e006", "parent": "2e213ee7-bed8-42e2-a04c-044180660801", "name": "Hide",
      "Control": { "width": { "mode": "grow" } },
      "Button": { "text": "Hide the picture" },
      "connections": [ { "on": "Button.Pressed", "to": "54f7d739-4aef-4acc-9b50-a9c1418755f4", "call": "Entity.SetEnabled", "with": { "value": false } } ]
    },
    { "uuid": "ad76a0a3-a21f-490b-9022-35cda2c5f4e5", "parent": "2e213ee7-bed8-42e2-a04c-044180660801", "name": "Disabled", "Control": { "width": { "mode": "grow" } }, "Button": { "text": "Disabled", "disabled": true } },
    { "uuid": "1162deb8-c9f8-4f7f-9813-1f9ba503368a", "parent": "5238e4ca-9e09-4836-98f6-dd7dbc71c7b8", "name": "Frame", "Control": { "width": { "mode": "fixed", "value": 330 }, "height": { "mode": "fixed", "value": 220 }, "type_variation": "Frame" }, "PanelContainer": {} },
    { "uuid": "54f7d739-4aef-4acc-9b50-a9c1418755f4", "parent": "1162deb8-c9f8-4f7f-9813-1f9ba503368a", "name": "Picture", "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } }, "TextureRect": { "texture": "{{Asset:Assets/Landscape.png}}" } },
    {
      "uuid": "8d3123e8-bc94-4063-b685-a76fe92a6062", "parent": "9de01444-bc63-43a8-8f1d-ca3d96e70233", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "98055aab-0de4-4bc7-873c-b49bd824e0fb", "parent": "8d3123e8-bc94-4063-b685-a76fe92a6062", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "A click sends Pressed. A connection of the button, made in the inspector, says what happens then: here it calls Set Enabled of the picture. There is no script on this page." } },
    { "uuid": "43a5ac4d-0c9e-4e48-b803-75de85543c1a", "parent": "8d3123e8-bc94-4063-b685-a76fe92a6062", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Disabled is a switch of the Button. Such a button takes no click, and the arrow keys pass it over." } },
    { "uuid": "b6cf0de0-0510-4b8f-8ca8-8e6824a510d1", "parent": "8d3123e8-bc94-4063-b685-a76fe92a6062", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "How a button looks when it is pointed at, pressed or disabled is in the theme, Assets/Light.json." } }
  ]
}
