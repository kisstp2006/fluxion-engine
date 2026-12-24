{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001001",
      "name": "Board",
      "CanvasLayer": {},
      "Control": { "theme": "{{Asset:Assets/Theme.json}}", "type_variation": "Backdrop" },
      "CenterContainer": {},
      "PanelContainer": {},
      "scripts": [
        {
          "type": "{{Namespace}}.Board",
          "Cards": "3b9d51e4-77c2-4f13-8a60-5d21f0001003",
          "Tries": "3b9d51e4-77c2-4f13-8a60-5d21f0001006",
          "Best": "3b9d51e4-77c2-4f13-8a60-5d21f0001007",
          "Result": "3b9d51e4-77c2-4f13-8a60-5d21f0001012",
          "WonPanel": "3b9d51e4-77c2-4f13-8a60-5d21f0001010",
          "AgainButton": "3b9d51e4-77c2-4f13-8a60-5d21f0001013"
        }
      ],
      "connections": [
        { "on": "Board.Paired", "to": "3b9d51e4-77c2-4f13-8a60-5d21f0001014", "call": "AudioPlayer.Play" },
        { "on": "Board.Missed", "to": "3b9d51e4-77c2-4f13-8a60-5d21f0001015", "call": "AudioPlayer.Play" },
        { "on": "Board.Won", "to": "3b9d51e4-77c2-4f13-8a60-5d21f0001016", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001002",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001001",
      "name": "Table",
      "Control": {},
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 56 }
    },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001003",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001002",
      "name": "Cards",
      "Control": { "width": { "mode": "fixed", "value": 532 } },
      "BoxContainer": { "direction": "horizontal", "wrap": true, "separation": 12, "wrap_separation": 12 }
    },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000001", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 1", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000002", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 2", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000003", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 3", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000004", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 4", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000005", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 5", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000006", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 6", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000007", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 7", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000008", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 8", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000009", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 9", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000010", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 10", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000011", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 11", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000012", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 12", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000013", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 13", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000014", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 14", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000015", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 15", "instance": "{{Asset:scenes/card.json}}" },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0000016", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001003", "name": "Card 16", "instance": "{{Asset:scenes/card.json}}" },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001004",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001002",
      "name": "Side",
      "Control": { "width": { "mode": "fixed", "value": 280 } },
      "BoxContainer": { "separation": 14 }
    },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001005", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004", "name": "Title", "Control": { "type_variation": "Heading" }, "Label": { "text": "Pairs" } },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001009",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004",
      "name": "Hint",
      "Control": { "type_variation": "Hint", "width": { "mode": "grow" } },
      "Label": { "text": "Turn two cards at a time and find all the pairs. Click them, or go with the arrow keys and press Enter, or use a gamepad." }
    },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001017", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004", "name": "Space", "Control": { "height": { "mode": "fixed", "value": 20 } } },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001006", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004", "name": "Tries", "Control": { "type_variation": "Number" }, "Label": { "text": "Tries" } },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001007", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004", "name": "Best", "Control": { "type_variation": "Hint" }, "Label": { "text": "Best" } },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001008",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001004",
      "name": "Deal again",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 46 } },
      "Button": { "text": "Deal again" },
      "Focus": {},
      "MouseCursor": { "shape": "pointing_hand" },
      "connections": [{ "on": "Button.Pressed", "to": "3b9d51e4-77c2-4f13-8a60-5d21f0001001", "call": "{{Namespace}}.Board.Restart" }]
    },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001010",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001001",
      "name": "Won",
      "Control": { "width": { "mode": "fixed", "value": 440 }, "type_variation": "Won" },
      "Popup": { "close_on_click_outside": false, "veil": { "r": 0.03, "g": 0.06, "b": 0.09, "a": 0.7 } },
      "PanelContainer": {},
      "BoxContainer": { "alignment_x": "center", "separation": 18 }
    },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001011", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001010", "name": "Well done", "Control": { "type_variation": "Heading" }, "Label": { "text": "Well done!" } },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001012", "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001010", "name": "Result", "Control": { "type_variation": "Body" }, "Label": { "text": "You found all pairs." } },
    {
      "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001013",
      "parent": "3b9d51e4-77c2-4f13-8a60-5d21f0001010",
      "name": "Play again",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 50 }, "type_variation": "Primary" },
      "Button": { "text": "Play again" },
      "Focus": {},
      "MouseCursor": { "shape": "pointing_hand" },
      "connections": [{ "on": "Button.Pressed", "to": "3b9d51e4-77c2-4f13-8a60-5d21f0001001", "call": "{{Namespace}}.Board.Restart" }]
    },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001014", "name": "Sound of a pair", "AudioPlayer": { "clip": "{{Asset:Assets/Pair.wav}}" } },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001015", "name": "Sound of a miss", "AudioPlayer": { "clip": "{{Asset:Assets/Miss.wav}}" } },
    { "uuid": "3b9d51e4-77c2-4f13-8a60-5d21f0001016", "name": "Sound of winning", "AudioPlayer": { "clip": "{{Asset:Assets/Won.wav}}" } }
  ]
}
