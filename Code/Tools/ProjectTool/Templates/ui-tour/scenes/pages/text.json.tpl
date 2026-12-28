{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "58e75575-114b-40c5-883b-1094f92d2a94", "name": "Text and pictures",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 }
    },
    {
      "uuid": "285aace6-9371-40a5-aa02-7bf469a20204", "parent": "58e75575-114b-40c5-883b-1094f92d2a94", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "4e67dff0-0aa1-4a32-9531-06b6ca81a643", "parent": "285aace6-9371-40a5-aa02-7bf469a20204", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Text and pictures" } },
    { "uuid": "f950c9c8-0bef-404b-8f2b-a0f30ebcff49", "parent": "285aace6-9371-40a5-aa02-7bf469a20204", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/text.json" } },
    {
      "uuid": "d0b21e53-277f-45da-b61f-1e7bc277b1c2", "parent": "58e75575-114b-40c5-883b-1094f92d2a94", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal", "separation": 40, "alignment_y": "center" }
    },
    {
      "uuid": "f8ac1286-7ed2-4ab0-801f-b1df37fdaa0b", "parent": "d0b21e53-277f-45da-b61f-1e7bc277b1c2", "name": "Texts",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "separation": 14 }
    },
    { "uuid": "87e74099-eab2-47dc-a14b-8ca4e7872313", "parent": "f8ac1286-7ed2-4ab0-801f-b1df37fdaa0b", "name": "Heading", "Control": { "type_variation": "Heading" }, "Label": { "text": "A heading" } },
    { "uuid": "056eeab1-56da-4957-90cd-e24ba1198233", "parent": "f8ac1286-7ed2-4ab0-801f-b1df37fdaa0b", "name": "Plain text", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "A label breaks into lines by itself where there is no more room for its words." } },
    { "uuid": "9fb8b040-b9e4-4b87-a0a0-f0a693b8a8e4", "parent": "f8ac1286-7ed2-4ab0-801f-b1df37fdaa0b", "name": "Hint", "Control": { "width": { "mode": "grow" }, "type_variation": "Hint" }, "Label": { "text": "A hint is smaller and paler." } },
    { "uuid": "da11fcd1-d026-4c8c-8a98-c6a7ef4651e0", "parent": "f8ac1286-7ed2-4ab0-801f-b1df37fdaa0b", "name": "Rich text", "Control": { "width": { "mode": "grow" } }, "RichText": { "text": "Rich text has {color=#D2562B|colours} and {size=21|sizes} within one line." } },
    {
      "uuid": "e886a502-3de7-40ad-845e-b097caf033d9", "parent": "d0b21e53-277f-45da-b61f-1e7bc277b1c2", "name": "Pictures",
      "Control": {},
      "BoxContainer": { "direction": "horizontal", "separation": 14 }
    },
    { "uuid": "56e5edb5-ead0-40a7-858d-9359e8690290", "parent": "e886a502-3de7-40ad-845e-b097caf033d9", "name": "Fill", "Control": {}, "BoxContainer": { "alignment_x": "center", "separation": 8 } },
    { "uuid": "b9d34188-e9da-43f6-b9f7-c5b7e2a57531", "parent": "56e5edb5-ead0-40a7-858d-9359e8690290", "name": "Frame", "Control": { "width": { "mode": "fixed", "value": 126 }, "height": { "mode": "fixed", "value": 168 }, "type_variation": "Frame", "clip": true }, "PanelContainer": {}, "CenterContainer": {} },
    { "uuid": "f1022261-b9b3-4649-9061-fdd638b92299", "parent": "b9d34188-e9da-43f6-b9f7-c5b7e2a57531", "name": "Picture", "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } }, "TextureRect": { "texture": "{{Asset:Assets/Landscape.png}}", "stretch": "fill" } },
    { "uuid": "a112ae45-29df-4ad6-9855-85141bf2bd8b", "parent": "56e5edb5-ead0-40a7-858d-9359e8690290", "name": "Text", "Control": { "type_variation": "Hint" }, "Label": { "text": "Fill" } },
    { "uuid": "a71b7ae0-4311-4cca-9494-5ea3a3048f82", "parent": "e886a502-3de7-40ad-845e-b097caf033d9", "name": "Contain", "Control": {}, "BoxContainer": { "alignment_x": "center", "separation": 8 } },
    { "uuid": "bb43f892-5ec3-4a4f-934f-e37da8e79b31", "parent": "a71b7ae0-4311-4cca-9494-5ea3a3048f82", "name": "Frame", "Control": { "width": { "mode": "fixed", "value": 126 }, "height": { "mode": "fixed", "value": 168 }, "type_variation": "Frame", "clip": true }, "PanelContainer": {}, "CenterContainer": {} },
    { "uuid": "705b73f8-6281-428f-9621-91b2a62d9fb7", "parent": "bb43f892-5ec3-4a4f-934f-e37da8e79b31", "name": "Picture", "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } }, "TextureRect": { "texture": "{{Asset:Assets/Landscape.png}}", "stretch": "contain" } },
    { "uuid": "825abe3c-cfd6-43eb-b4b6-bf7c31350da0", "parent": "a71b7ae0-4311-4cca-9494-5ea3a3048f82", "name": "Text", "Control": { "type_variation": "Hint" }, "Label": { "text": "Contain" } },
    { "uuid": "b5b753a4-572a-49db-a84c-d8bcc0998f30", "parent": "e886a502-3de7-40ad-845e-b097caf033d9", "name": "Cover", "Control": {}, "BoxContainer": { "alignment_x": "center", "separation": 8 } },
    { "uuid": "729e8f06-9aa3-4406-832a-5784961ceb06", "parent": "b5b753a4-572a-49db-a84c-d8bcc0998f30", "name": "Frame", "Control": { "width": { "mode": "fixed", "value": 126 }, "height": { "mode": "fixed", "value": 168 }, "type_variation": "Frame", "clip": true }, "PanelContainer": {}, "CenterContainer": {} },
    { "uuid": "b073aa5e-5489-4847-9ffc-0ebdd29830a0", "parent": "729e8f06-9aa3-4406-832a-5784961ceb06", "name": "Picture", "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } }, "TextureRect": { "texture": "{{Asset:Assets/Landscape.png}}", "stretch": "cover" } },
    { "uuid": "c3a1fba9-3621-43b9-88ab-64b3de5bf424", "parent": "b5b753a4-572a-49db-a84c-d8bcc0998f30", "name": "Text", "Control": { "type_variation": "Hint" }, "Label": { "text": "Cover" } },
    {
      "uuid": "457730f4-5ed3-4f31-86f2-495305656e28", "parent": "58e75575-114b-40c5-883b-1094f92d2a94", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "14f9638e-7756-4e7a-b4c9-b3b5d6265c07", "parent": "457730f4-5ed3-4f31-86f2-495305656e28", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "A Label shows plain words. A Rich Text has marks in it: {color=#D2562B|red} is one word in red." } },
    { "uuid": "55c59916-f13d-4594-8c04-6c63e992c2ee", "parent": "457730f4-5ed3-4f31-86f2-495305656e28", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Size and colour come from the theme, Assets/Light.json. Type Variation picks a look in it, such as Heading or Hint." } },
    { "uuid": "ce2db0fa-6635-475a-8ab8-b53c5075e86e", "parent": "457730f4-5ed3-4f31-86f2-495305656e28", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "The three pictures are one file in frames of one size. Stretch of the Texture Rect says how it fits, and Clip of the frame cuts off what is too much." } }
  ]
}
