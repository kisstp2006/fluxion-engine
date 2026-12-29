{
  "fluxion_graph": 2,
  "name": "Round",
  "doc": "Says when every star is collected, and begins again when the player asks for it.",
  "variables": [
    { "name": "hint", "type": "fx_scripting_handle", "exported": true, "doc": "The line at the bottom.", "hints": { "pointsAt": "Text2D" } },
    { "name": "won", "type": "ReflectStr", "default": "All stars collected!     Press R to fly again", "exported": true, "doc": "What it says once every star is collected.", "hints": { "multiline": true } }
  ],
  "functions": [
    { "name": "OnStart", "kind": "hook",
      "nodes": [
        { "id": 1, "kind": "entry", "at": [72, 96] },
        { "id": 2, "kind": "call", "member": "Things.FirstInGroup", "at": [72, 240], "values": { "group": "star" } },
        { "id": 3, "kind": "thing.there", "at": [336, 240] },
        { "id": 4, "kind": "logic.not", "at": [552, 240] },
        { "id": 5, "kind": "flow.wait_until", "at": [768, 96] },
        { "id": 6, "kind": "var.get", "member": "hint", "at": [768, 264] },
        { "id": 7, "kind": "var.get", "member": "won", "at": [768, 360] },
        { "id": 8, "kind": "call", "member": "TextExtensions.SetText", "at": [1032, 96] }
      ],
      "links": [
        { "from": { "node": 1, "pin": "then" }, "to": { "node": 5, "pin": "in" } },
        { "from": { "node": 5, "pin": "then" }, "to": { "node": 8, "pin": "in" } },
        { "from": { "node": 2, "pin": "value" }, "to": { "node": 3, "pin": "of" } },
        { "from": { "node": 3, "pin": "value" }, "to": { "node": 4, "pin": "a" } },
        { "from": { "node": 4, "pin": "value" }, "to": { "node": 5, "pin": "condition" } },
        { "from": { "node": 6, "pin": "value" }, "to": { "node": 8, "pin": "entity" } },
        { "from": { "node": 7, "pin": "value" }, "to": { "node": 8, "pin": "text" } }
      ] },
    { "name": "OnUpdate", "kind": "hook",
      "nodes": [
        { "id": 1, "kind": "entry", "at": [72, 96] },
        { "id": 2, "kind": "call", "member": "InputActions.JustPressed", "at": [72, 240], "values": { "action": "again" } },
        { "id": 3, "kind": "flow.branch", "at": [360, 96] },
        { "id": 4, "kind": "call", "member": "GameState.ChangeScene", "at": [648, 96], "values": { "path": "{{Asset:scenes/main.json}}" } },
        { "id": 5, "kind": "call", "member": "InputActions.JustPressed", "at": [360, 336], "values": { "action": "quit" } },
        { "id": 6, "kind": "flow.branch", "at": [648, 264] },
        { "id": 7, "kind": "call", "member": "GameState.Quit", "at": [912, 264] }
      ],
      "links": [
        { "from": { "node": 1, "pin": "then" }, "to": { "node": 3, "pin": "in" } },
        { "from": { "node": 2, "pin": "value" }, "to": { "node": 3, "pin": "condition" } },
        { "from": { "node": 3, "pin": "true" }, "to": { "node": 4, "pin": "in" } },
        { "from": { "node": 3, "pin": "false" }, "to": { "node": 6, "pin": "in" } },
        { "from": { "node": 5, "pin": "value" }, "to": { "node": 6, "pin": "condition" } },
        { "from": { "node": 6, "pin": "true" }, "to": { "node": 7, "pin": "in" } }
      ] }
  ]
}
