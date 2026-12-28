{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "8103cb17-525b-417a-b270-b6f250532166", "name": "Boxes",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 }
    },
    {
      "uuid": "699cdf6a-0429-4724-96e5-43f9fd992f1a", "parent": "8103cb17-525b-417a-b270-b6f250532166", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "3a4ec61a-9526-41c3-af85-392fed7b014c", "parent": "699cdf6a-0429-4724-96e5-43f9fd992f1a", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Boxes" } },
    { "uuid": "a045e3c5-eb5b-47d1-80e5-eec7971d8e24", "parent": "699cdf6a-0429-4724-96e5-43f9fd992f1a", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/boxes.json" } },
    {
      "uuid": "cf2636c7-2d96-4fd3-9e19-fc3f9f4a02e9", "parent": "8103cb17-525b-417a-b270-b6f250532166", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal", "separation": 32 }
    },
    {
      "uuid": "3ead499f-1db9-4083-a311-335443e93d25", "parent": "cf2636c7-2d96-4fd3-9e19-fc3f9f4a02e9", "name": "Rows",
      "Control": { "width": { "mode": "grow", "weight": 2 } },
      "BoxContainer": { "separation": 10 }
    },
    { "uuid": "4aa04582-5f99-40ee-a7ed-49684c947714", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Text of the sizes", "Control": { "type_variation": "Hint" }, "Label": { "text": "A row: fit, fixed and grow" } },
    {
      "uuid": "db2ff4d4-8579-41bb-8c6f-4e768ae60b78", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Sizes",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "separation": 12 }
    },
    { "uuid": "3d8f8db1-bda6-40d4-a2fd-a2bf8c7eeb7d", "parent": "db2ff4d4-8579-41bb-8c6f-4e768ae60b78", "name": "Fit", "Control": { "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Fit" } },
    { "uuid": "c7482e90-1899-4335-b542-3922d5c8afbc", "parent": "db2ff4d4-8579-41bb-8c6f-4e768ae60b78", "name": "Fixed", "Control": { "width": { "mode": "fixed", "value": 160 }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Fixed: 160", "horizontal_alignment": "center" } },
    { "uuid": "d629c1db-8101-4bdb-b7a1-7f7fbf58f458", "parent": "db2ff4d4-8579-41bb-8c6f-4e768ae60b78", "name": "Grow", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Grow", "horizontal_alignment": "center" } },
    { "uuid": "7d01e84a-7a57-4905-9419-2bc60d60508a", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Text of the shares", "Control": { "type_variation": "Hint" }, "Label": { "text": "Three that grow, by a weight of 1, 2 and 1" } },
    {
      "uuid": "24f816c0-3e7d-4b5e-b149-2079cbffe34d", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Shares",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "separation": 12 }
    },
    { "uuid": "0bac0f42-f1b7-484a-8aa9-a51ef97f0fa8", "parent": "24f816c0-3e7d-4b5e-b149-2079cbffe34d", "name": "First share", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "1", "horizontal_alignment": "center" } },
    { "uuid": "cb3b13a1-bad5-4745-b542-7217431376bb", "parent": "24f816c0-3e7d-4b5e-b149-2079cbffe34d", "name": "Second share", "Control": { "width": { "mode": "grow", "weight": 2 }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "2", "horizontal_alignment": "center" } },
    { "uuid": "789362c7-4874-4bce-87ce-7b7eefabfe9c", "parent": "24f816c0-3e7d-4b5e-b149-2079cbffe34d", "name": "Third share", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "1", "horizontal_alignment": "center" } },
    { "uuid": "d5368301-a902-48e1-9f35-c06bd8143976", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Text of the gap", "Control": { "type_variation": "Hint" }, "Label": { "text": "The same with a gap of 40" } },
    {
      "uuid": "eaea7b46-8339-463a-a11f-6ed2b97853b4", "parent": "3ead499f-1db9-4083-a311-335443e93d25", "name": "Wide gap",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "separation": 40 }
    },
    { "uuid": "1e6e7cb0-7eb7-466f-bdcc-a8b8789da947", "parent": "eaea7b46-8339-463a-a11f-6ed2b97853b4", "name": "First share", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "1", "horizontal_alignment": "center" } },
    { "uuid": "56258ca6-666f-4b0d-adc6-6aeb7011bbfc", "parent": "eaea7b46-8339-463a-a11f-6ed2b97853b4", "name": "Second share", "Control": { "width": { "mode": "grow", "weight": 2 }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "2", "horizontal_alignment": "center" } },
    { "uuid": "9bdc7c59-263d-4755-8ebf-82aefd0e9581", "parent": "eaea7b46-8339-463a-a11f-6ed2b97853b4", "name": "Third share", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "1", "horizontal_alignment": "center" } },
    {
      "uuid": "b793d73f-3ff4-4c4e-b634-faac0aecec03", "parent": "cf2636c7-2d96-4fd3-9e19-fc3f9f4a02e9", "name": "Column",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "BoxContainer": { "separation": 10 }
    },
    { "uuid": "c97ee97d-8cbd-4f01-a1a7-b12490fd5714", "parent": "b793d73f-3ff4-4c4e-b634-faac0aecec03", "name": "Text of the column", "Control": { "type_variation": "Hint" }, "Label": { "text": "A column" } },
    { "uuid": "865fc900-ca87-47c0-8b91-3974829735a0", "parent": "b793d73f-3ff4-4c4e-b634-faac0aecec03", "name": "Top", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Fit", "horizontal_alignment": "center" } },
    { "uuid": "c29b1abd-af3d-4333-a04c-918a582fddaf", "parent": "b793d73f-3ff4-4c4e-b634-faac0aecec03", "name": "Middle", "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Grow", "horizontal_alignment": "center", "vertical_alignment": "center" } },
    { "uuid": "020163ad-e508-4cd8-87ab-2c5f4d09c0de", "parent": "b793d73f-3ff4-4c4e-b634-faac0aecec03", "name": "Bottom", "Control": { "width": { "mode": "grow" }, "type_variation": "Box" }, "PanelContainer": {}, "Label": { "text": "Fit", "horizontal_alignment": "center" } },
    {
      "uuid": "53710a30-4087-49ff-af6c-e5712487ea58", "parent": "8103cb17-525b-417a-b270-b6f250532166", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "651929bf-2645-46ee-8ce0-30ba778a5fcf", "parent": "53710a30-4087-49ff-af6c-e5712487ea58", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "A Box Container puts what is in it side by side or one below the other. Its Separation is the gap between them." } },
    { "uuid": "5463ea95-1452-455a-96aa-c79f69d06810", "parent": "53710a30-4087-49ff-af6c-e5712487ea58", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Width and Height of a Control say how large it is: Fit is as large as what is in it, Fixed is a number of pixels, and Grow takes what is left." } },
    { "uuid": "20757055-0ec0-4a8e-a4c9-c000ebfd5706", "parent": "53710a30-4087-49ff-af6c-e5712487ea58", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Make the window wider: only the boxes that grow get wider." } }
  ]
}
