{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "name": "A list",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 },
      "scripts": [ { "type": "{{Namespace}}.ShoppingList", "Row": "{{Asset:scenes/row.json}}", "Rows": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "NewItem": "445f578b-cd03-4650-b8e3-1337d5463f1c" } ]
    },
    {
      "uuid": "019e524e-26f0-4324-8249-b2fa2692b691", "parent": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "e4023992-6db5-4fdc-9bb8-2caa5e27847e", "parent": "019e524e-26f0-4324-8249-b2fa2692b691", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "A list" } },
    { "uuid": "497131d9-fb64-4f14-b809-0e342ff9235c", "parent": "019e524e-26f0-4324-8249-b2fa2692b691", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/list.json, scenes/row.json, Game/ShoppingList.cs" } },
    {
      "uuid": "0b31da59-91b2-48bc-94fc-269bf5037a69", "parent": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "separation": 14 }
    },
    {
      "uuid": "ee0e2a54-701b-489d-86c8-36e1cd2fb5fe", "parent": "0b31da59-91b2-48bc-94fc-269bf5037a69", "name": "New item",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "separation": 12 }
    },
    {
      "uuid": "445f578b-cd03-4650-b8e3-1337d5463f1c", "parent": "ee0e2a54-701b-489d-86c8-36e1cd2fb5fe", "name": "Text",
      "Control": { "width": { "mode": "grow" } },
      "LineEdit": { "placeholder_text": "What else do we need?", "max_length": 40 },
      "connections": [ { "on": "LineEdit.Submitted", "to": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "call": "{{Namespace}}.ShoppingList.Add" } ]
    },
    {
      "uuid": "98f0a500-4f97-494d-bc08-8d5293817873", "parent": "ee0e2a54-701b-489d-86c8-36e1cd2fb5fe", "name": "Add",
      "Control": { "type_variation": "Primary" },
      "Button": { "text": "Add" },
      "connections": [ { "on": "Button.Pressed", "to": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "call": "{{Namespace}}.ShoppingList.Add" } ]
    },
    {
      "uuid": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "parent": "0b31da59-91b2-48bc-94fc-269bf5037a69", "name": "Rows",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "ScrollContainer": {},
      "MarginContainer": { "margin": { "right": 16 } },
      "BoxContainer": { "separation": 8 }
    },
    { "uuid": "dd8ab6c4-f6c7-4a48-b563-e85f2ed6c655", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Apples", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Apples" } },
    { "uuid": "acc3d861-f9bf-41fd-8ebe-d51532d9b30d", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Bread", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Bread" } },
    { "uuid": "cd16fa88-0574-418b-ab6e-48e5b9ee9a20", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Butter", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Butter" } },
    { "uuid": "fee8b39b-5488-492c-bc65-c4b4da7a392c", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Coffee", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Coffee" } },
    { "uuid": "e854c832-0a18-4142-a3cb-b22d802a1a26", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Eggs", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Eggs" } },
    { "uuid": "1ba3be08-e43e-4f08-858c-360a4851160c", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Milk", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Milk" } },
    { "uuid": "14cdd92f-2f20-451e-8748-6c46133892ff", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Oranges", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Oranges" } },
    { "uuid": "d457c4ee-7dd2-4be6-935e-195982e3c79d", "parent": "d909c8f0-f383-4f20-9a0b-2d773fa5bbea", "name": "Tea", "instance": "{{Asset:scenes/row.json}}", "Label": { "text": "Tea" } },
    {
      "uuid": "990c07ac-8d3c-407c-a592-b092979b6db6", "parent": "96622600-518b-4f1e-b9ed-98a6acb4d9d5", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "697df88e-19a3-4321-a4fa-99b63dda4e94", "parent": "990c07ac-8d3c-407c-a592-b092979b6db6", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Every row is a copy of scenes/row.json. Change that scene, and all rows change." } },
    { "uuid": "2ebd86d1-1c85-4a0d-a360-3ec98d04c739", "parent": "990c07ac-8d3c-407c-a592-b092979b6db6", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Add makes one more copy while the game runs. Remove needs no script: a connection in the scene of the row calls Despawn." } },
    { "uuid": "4382ef28-1d1d-4acb-96db-df5f928e9a96", "parent": "990c07ac-8d3c-407c-a592-b092979b6db6", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "The rows are in a Scroll Container, which scrolls by the wheel, by its bar or by pulling." } }
  ]
}
