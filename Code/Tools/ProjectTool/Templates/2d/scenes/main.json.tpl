{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "583a2eab-b1d2-44b8-bdf6-6db363222dba",
      "name": "Background",
      "Background2D": { "color": { "r": 0.09019608, "g": 0.09019608, "b": 0.19215688, "a": 1 } }
    },
    {
      "uuid": "48ab9af6-2d9f-402b-b990-0b56c1c4cc1c",
      "name": "Camera",
      "Camera2D": { "fit_width": 960, "fit_height": 540 },
      "Transform2D": { "x": 480, "y": 270 }
    },
    {
      "uuid": "21fb29f0-675e-43ab-bac1-44e710f13b14",
      "name": "Valley",
      "Sprite": {
        "texture": "{{Asset:Assets/Valley.png}}",
        "width": 960,
        "height": 540,
        "layer": -1
      },
      "Transform2D": { "x": 480, "y": 270 }
    },
    {
      "uuid": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11",
      "name": "Game",
      "scripts": [
        { "type": "{{Namespace}}.Round", "Hint": "b6d0e79b-e7e7-4814-bb8f-467f9ceace94" },
        { "type": "{{Namespace}}.Quit" }
      ],
      "connections": [ { "on": "Round.Restarted", "to": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "call": "{{Namespace}}.Balloon.Restart" } ]
    },
    {
      "uuid": "cb1f0c24-b108-4f0e-80de-7706edca7a0f",
      "name": "Balloon",
      "groups": ["player"],
      "scripts": [ { "type": "{{Namespace}}.Balloon" } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Balloon.png}}",
        "width": 78,
        "height": 99,
        "layer": 1
      },
      "Transform2D": { "x": 346, "y": 239 }
    },
    {
      "uuid": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Stars",
      "Transform2D": {}
    },
    {
      "uuid": "c48b8b11-c802-4060-84db-4b2f050c3052",
      "parent": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Star 1",
      "scripts": [ { "type": "{{Namespace}}.Star", "Balloon": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "Slot": "7f93f915-f7d5-4b1c-a1c4-762e7a845bce" } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 148, "y": 281 },
      "connections": [ { "on": "Star.Collected", "to": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11", "call": "{{Namespace}}.Round.Count" } ]
    },
    {
      "uuid": "5d40320e-bf08-4a0d-85b1-9e45e1fd414f",
      "parent": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Star 2",
      "scripts": [ { "type": "{{Namespace}}.Star", "Balloon": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "Slot": "7678928a-73d8-43ac-a206-c3f0b1440918", "Phase": 1 } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 301, "y": 112 },
      "connections": [ { "on": "Star.Collected", "to": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11", "call": "{{Namespace}}.Round.Count" } ]
    },
    {
      "uuid": "3d838f36-ded7-4c90-a67c-0631b5ee0119",
      "parent": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Star 3",
      "scripts": [ { "type": "{{Namespace}}.Star", "Balloon": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "Slot": "cb633225-73ea-40c6-9b0a-824746ab5192", "Phase": 2 } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 457, "y": 349 },
      "connections": [ { "on": "Star.Collected", "to": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11", "call": "{{Namespace}}.Round.Count" } ]
    },
    {
      "uuid": "745f12a1-aafb-477a-8f2b-ea526b498cd2",
      "parent": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Star 4",
      "scripts": [ { "type": "{{Namespace}}.Star", "Balloon": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "Slot": "e7f3babf-bb8b-4434-a737-69e083e95e12", "Phase": 3 } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 604, "y": 137 },
      "connections": [ { "on": "Star.Collected", "to": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11", "call": "{{Namespace}}.Round.Count" } ]
    },
    {
      "uuid": "1f811cb8-8199-4d5a-9467-25b98a28173c",
      "parent": "22255071-2eb6-42e7-b854-25dc5ecaa147",
      "name": "Star 5",
      "scripts": [ { "type": "{{Namespace}}.Star", "Balloon": "cb1f0c24-b108-4f0e-80de-7706edca7a0f", "Slot": "66718af4-6ac4-4767-ab62-c7a892893617", "Phase": 4 } ],
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 810, "y": 263 },
      "connections": [ { "on": "Star.Collected", "to": "0f6d3c52-7d3c-4c0b-9b0e-5a4f0c8f6a11", "call": "{{Namespace}}.Round.Count" } ]
    },
    {
      "uuid": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slots",
      "Transform2D": {}
    },
    {
      "uuid": "7f93f915-f7d5-4b1c-a1c4-762e7a845bce",
      "parent": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slot 1",
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "tint": { "r": 0.654902, "g": 0.6627451, "b": 0.9607844, "a": 0.4039216 },
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 416, "y": 32, "scale_x": 0.64, "scale_y": 0.64 }
    },
    {
      "uuid": "7678928a-73d8-43ac-a206-c3f0b1440918",
      "parent": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slot 2",
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "tint": { "r": 0.654902, "g": 0.6627451, "b": 0.9607844, "a": 0.4039216 },
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 448, "y": 32, "scale_x": 0.64, "scale_y": 0.64 }
    },
    {
      "uuid": "cb633225-73ea-40c6-9b0a-824746ab5192",
      "parent": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slot 3",
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "tint": { "r": 0.654902, "g": 0.6627451, "b": 0.9607844, "a": 0.4039216 },
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 480, "y": 32, "scale_x": 0.64, "scale_y": 0.64 }
    },
    {
      "uuid": "e7f3babf-bb8b-4434-a737-69e083e95e12",
      "parent": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slot 4",
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "tint": { "r": 0.654902, "g": 0.6627451, "b": 0.9607844, "a": 0.4039216 },
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 512, "y": 32, "scale_x": 0.64, "scale_y": 0.64 }
    },
    {
      "uuid": "66718af4-6ac4-4767-ab62-c7a892893617",
      "parent": "a0c5ec6d-0a5d-4264-8fb5-2ddbb0f48d9d",
      "name": "Slot 5",
      "Sprite": {
        "texture": "{{Asset:Assets/Star.png}}",
        "tint": { "r": 0.654902, "g": 0.6627451, "b": 0.9607844, "a": 0.4039216 },
        "width": 64,
        "height": 64
      },
      "Transform2D": { "x": 544, "y": 32, "scale_x": 0.64, "scale_y": 0.64 }
    },
    {
      "uuid": "b6d0e79b-e7e7-4814-bb8f-467f9ceace94",
      "name": "Hint",
      "Text2D": {
        "size": 34,
        "color": { "r": 1, "g": 0.9490197, "b": 0.854902, "a": 1 },
        "alignment": "center",
        "layer": 2,
        "text": "Collect the stars     •     WASD or arrows to fly     •     R to restart"
      },
      "Transform2D": { "x": 480, "y": 501, "scale_x": 0.5, "scale_y": 0.5 }
    }
  ]
}
