{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "name": "Fields",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 },
      "scripts": [ { "type": "{{Namespace}}.Fields", "Words": "e7768d3b-931e-4e8d-970e-344edc459da1", "Capitals": "5b078d4c-5e65-4231-b7d8-417f65cb31a0", "Shown": "c2b3b3cc-57e6-4a2f-aa81-1214f10c75a5", "Bar": "1c408b1e-a79b-482f-8651-565e318f9927" } ]
    },
    {
      "uuid": "cd49456d-52a0-46c0-aa2f-e2743fe4c0bb", "parent": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "ee2a8c36-9d23-47d3-a783-3004ce07d93e", "parent": "cd49456d-52a0-46c0-aa2f-e2743fe4c0bb", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Fields" } },
    { "uuid": "e3f75583-582c-4ea3-8a04-ed4685cc7f0b", "parent": "cd49456d-52a0-46c0-aa2f-e2743fe4c0bb", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/fields.json, Game/Fields.cs" } },
    {
      "uuid": "8c824d51-5bde-4645-a094-802f8fb52d85", "parent": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal", "separation": 48 }
    },
    {
      "uuid": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "parent": "8c824d51-5bde-4645-a094-802f8fb52d85", "name": "Fields",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "separation": 14 }
    },
    { "uuid": "330958db-0546-412f-91c5-67981e256f12", "parent": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "name": "Text of the words", "Control": { "type_variation": "Hint" }, "Label": { "text": "A line of text" } },
    {
      "uuid": "e7768d3b-931e-4e8d-970e-344edc459da1", "parent": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "name": "Words",
      "Control": { "width": { "mode": "grow" } },
      "LineEdit": { "text": "Good morning", "placeholder_text": "Write something", "max_length": 24 },
      "connections": [ { "on": "LineEdit.TextChanged", "to": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "call": "{{Namespace}}.Fields.ShowWords" } ]
    },
    {
      "uuid": "5b078d4c-5e65-4231-b7d8-417f65cb31a0", "parent": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "name": "Capitals",
      "Control": {},
      "CheckBox": { "text": "In capital letters" },
      "connections": [ { "on": "Button.Toggled", "to": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "call": "{{Namespace}}.Fields.ShowWords" } ]
    },
    { "uuid": "2040ae7d-9dab-4997-b2e9-fac4445220ac", "parent": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "name": "Text of the slider", "Control": { "type_variation": "Hint" }, "Label": { "text": "Drag this slider from 0 to 100" } },
    {
      "uuid": "72e8ac67-1c6a-4ae3-b71f-b297ace860f1", "parent": "8475fb09-f7c0-42cf-9d95-d459c087bc55", "name": "Slider",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 18 } },
      "Slider": { "max": 100, "step": 5, "value": 40 },
      "connections": [ { "on": "Slider.ValueChanged", "to": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "call": "{{Namespace}}.Fields.ShowAmount", "with": { "amount": { "from": "Value" } } } ]
    },
    {
      "uuid": "4a9acebe-cf6b-499b-983b-e4ea5d4025c1", "parent": "8c824d51-5bde-4645-a094-802f8fb52d85", "name": "What they change",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "separation": 14 }
    },
    { "uuid": "4d8b12fc-d103-4a1e-a55a-5288e1e9cce1", "parent": "4a9acebe-cf6b-499b-983b-e4ea5d4025c1", "name": "Text of the label", "Control": { "type_variation": "Hint" }, "Label": { "text": "The words in a label" } },
    { "uuid": "c2b3b3cc-57e6-4a2f-aa81-1214f10c75a5", "parent": "4a9acebe-cf6b-499b-983b-e4ea5d4025c1", "name": "Shown", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Good morning" } },
    { "uuid": "60e94702-6db0-4728-846b-b09b011627fa", "parent": "4a9acebe-cf6b-499b-983b-e4ea5d4025c1", "name": "Text of the bar", "Control": { "type_variation": "Hint" }, "Label": { "text": "A progress bar that follows the slider" } },
    { "uuid": "1c408b1e-a79b-482f-8651-565e318f9927", "parent": "4a9acebe-cf6b-499b-983b-e4ea5d4025c1", "name": "Bar", "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 26 } }, "ProgressBar": { "max": 100, "value": 40 } },
    {
      "uuid": "4f5c5269-7792-48a1-a368-9766522f747c", "parent": "5a0fc7c0-4f61-4484-b0c5-2be46b9c20a7", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "cce1732b-7a69-4297-b248-4704f619207a", "parent": "4f5c5269-7792-48a1-a368-9766522f747c", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Each field sends a message when it changes: Text Changed, Toggled and Value Changed. Connections give them to the script on the page." } },
    { "uuid": "f48a99b2-d7b5-4f41-bfb5-458acb79eca6", "parent": "4f5c5269-7792-48a1-a368-9766522f747c", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "The slider's message has the new value in it, and the connection hands that on to the method." } },
    { "uuid": "b750f48b-924d-4f08-aefd-7a7c6fede11c", "parent": "4f5c5269-7792-48a1-a368-9766522f747c", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Step says how far the slider goes at a time, with the mouse and with the arrow keys." } }
  ]
}
