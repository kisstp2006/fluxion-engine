{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "b295c516-ec87-489d-9d18-bf0b1d1018db",
      "name": "Background",
      "Background2D": { "color": { "r": 0.05, "g": 0.06, "b": 0.12, "a": 1 } }
    },
    {
      "uuid": "6845f135-865b-49db-8d5a-79d53ff735f6",
      "name": "Camera",
      "Transform2D": { "x": 1392, "y": 1200 },
      "Camera2D": { "fit_width": 1920, "fit_height": 1080 },
      "PicturePasses2D": { "passes": [{ "pass": "{{Asset:Assets/Evening.matpass}}", "strength": 0.8 }, { "pass": "{{Asset:Assets/Hurt.matpass}}", "strength": 0 }] },
      "scripts": [
        { "type": "{{Namespace}}.FollowCamera", "Machine": "6dd3147e-acf5-4221-bf53-bb38359b6d3d" },
        { "type": "{{Namespace}}.RedEdges", "Machine": "6dd3147e-acf5-4221-bf53-bb38359b6d3d" }
      ]
    },
    {
      "uuid": "3aec3c09-7fd3-4ec0-9937-b42e2ba9a82a",
      "name": "Ground",
      "Transform2D": {},
      "TileMap": { "tile_set": "{{Asset:Assets/Ground.tileset}}", "layer": -10, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "cells": {
        "0,0": "AAABAQACAQEAAAEBAAABAQAAAQEAAAEBAAABAQACAQEAAAEBAAABAQADAQEABQEBAAEBAQAFAQEAAAEBAAABAQAHAQEAAAEBAAABAQAAAQEAAQEBAAEBAQAAAQEAAwEBAAEBAQADAQEAAAEBAAEBAQAAAQEAAgEBAAABAQACAQEAAAEBAAMBAQABAQEABgEBAAABAQAAAQEAAAEBAAABAQABAQEABQEBAAEBAQAAAQEAAAEBAAEBAQAHAAEAAQABAAIBAQAAAQEAAAEBAAABAQACAQEAAQEBAAABAQAAAQEAAAEBAAUBAQAAAQEAAwEBAAEBAQAAAQEABgABAAQAAQAHAQEAAgEBAAABAQAAAQEAAAEBAAABAQAAAQEAAAEBAAABAQAAAQEAAAEBAAMBAQAAAQEAAAEBAAIAAQAEAAEAAQEBAAIBAQABAQEAAAEBAAABAQAAAQEAAQEBAAEBAQAAAQEAAwEBAAEBAQAAAQEAAQEBAAYBAQAFAAEABgABAAEBAQAAAQEAAAEBAAABAQAAAQEAAAEBAAABAQAAAQEAAgEBAAABAQAGAQEAAAEBAAEBAQADAAEAAQABAAEAAQAAAQEAAQEBAAABAQADAQEAAgEBAAABAQAAAQEAAgEBAAABAQAAAQEAAAEBAAABAQAHAAEABQABAAcAAQABAAEAAAEBAAABAQAFAAEAAQABAAYAAQACAAEABwABAAUAAQACAAEABwABAAUAAQAAAAEAAQABAAcAAQAGAAEAAAABAAIBAQAAAQEAAQABAAIAAQAHAAEABQABAAIAAQABAAEAAwABAAYAAQABAAEAAAABAAMAAQADAAEABAABAAEAAQAAAQEAAQEBAAUAAQACAAEABwABAAEAAQACAAEABgABAAcAAQAAAAEAAwABAAEAAQAAAAEABgABAAEAAQACAAEAAAEBAAABAQAAAQEAAQEBAAABAQAAAQEAAAEBAAABAQACAQEAAAEBAAMBAQAGAQEAAgABAAcAAQAEAAEABQABAAABAQADAQEAAQEBAAEBAQAAAQEAAgEBAAEBAQAAAQEAAQEBAAMBAQAAAQEAAAEBAAEBAQADAAEAAgABAAQAAQAAAQEAAAEBAAABAQAAAQEAAAEBAAIBAQACAQEAAAEBAAABAQACAQEAAAEBAAUBAQABAQEAAAEBAAQAAQAAAAEAAAEBAAABAQACAQEAAgEBAAcBAQAAAQEAAwEBAAABAQAAAQEAAQEBAAABAQAAAQEAAAEBAAABAQAEAAEABwABAAABAQAAAQEAAQEBAAABAQACAQEAAQEBAAIBAQADAQEAAAEBAAABAQAAAQEAAgEBAAIBAQABAQEAAAABAAUAAQ==",
        "0,1": "AAABAQABAQEAAAEBAAUBAQAFAQEAAQEBAAABAQAAAQEAAgEBAAABAQAAAQEAAAEBAAUBAQAHAQEABAABAAIAAQAAAQEAAAEBAAEBAQAAAQEAAQEBAAABAQAAAQEAAAEBAAIBAQACAQEAAAEBAAEBAQAAAQEAAAEBAAcBAQAAAQEAAAEBAAABAQAAAQEAAAEBAAABAQACAQEABgEBAAABAQAAAQEAAAEBAAIBAQABAQEAAAEBAAABAQAAAQEABQEBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==",
        "1,0": "AAABAQAAAQEAAAEBAAABAQABAQEAAwEBAAIBAQABAQEAAAEBAAEBAQAAAQEAAAEBAAABAQACAQEAAAEBAAAAAAAAAQEAAAEBAAEBAQAAAQEAAQEBAAABAQAAAQEAAQEBAAMBAQACAQEAAAEBAAABAQAAAQEAAAEBAAIBAQAAAAAAAQABAAABAQAAAQEABgEBAAIBAQAAAQEAAQEBAAABAQAAAQEABQEBAAABAQAAAQEAAQEBAAMBAQAAAQEAAAAAAAUAAQABAQEAAAEBAAABAQAAAQEAAAEBAAIBAQABAQEAAAEBAAYBAQAAAQEAAAEBAAABAQACAQEABQEBAAAAAAAGAAEAAwEBAAABAQABAQEAAAEBAAMBAQABAQEAAgEBAAUBAQAAAQEAAAEBAAABAQABAQEAAAEBAAABAQAAAAAABQABAAIBAQAAAQEAAgEBAAABAQAAAQEAAgEBAAcBAQABAQEAAQEBAAEBAQAHAQEAAAEBAAIBAQABAQEAAAAAAAcAAQABAAEAAAEBAAABAQAAAQEAAwEBAAABAQAAAQEAAwEBAAABAQADAQEAAAEBAAcBAQAAAQEAAQEBAAAAAAAGAAEABgABAAMAAQAAAQEAAwEBAAABAQAAAQEAAAEBAAYBAQAAAQEAAQEBAAABAQABAQEAAAEBAAABAQAAAAAAAAABAAAAAQAFAAEAAgABAAIAAQAHAAEABAABAAEAAQADAAEABgABAAUAAQAGAAEAAAABAAABAQABAQEAAAAAAAcAAQAAAAEAAQABAAMAAQAAAAEAAQABAAIAAQACAAEAAgABAAIAAQACAAEAAgABAAUAAQAAAQEAAQEBAAAAAAAFAAEABAABAAAAAQAHAAEABwABAAQAAQAAAAEAAgABAAUAAQAEAAEAAAABAAIAAQABAAEAAAEBAAABAQAAAAAABwABAAIAAQAFAAEAAQEBAAABAQAAAQEAAgEBAAMBAQADAQEAAQEBAAMBAQACAQEAAQEBAAABAQAAAQEAAAAAAAAAAQAHAAEAAAEBAAUBAQAHAQEABwEBAAABAQAAAQEAAAEBAAEBAQABAQEAAAEBAAABAQAAAQEABQEBAAAAAAADAAEAAAEBAAABAQADAQEAAgEBAAEBAQABAQEAAgEBAAIBAQAAAQEAAAEBAAIBAQAAAQEAAAEBAAMBAQAAAAAAAgABAAMBAQADAQEAAAEBAAIBAQABAQEAAgEBAAABAQAAAQEAAAEBAAABAQAAAQEABwEBAAMBAQAAAQEAAAAAAAAAAQAAAQEAAAEBAAABAQAAAQEAAAEBAAEBAQAAAQEAAAEBAAABAQAFAQEAAAEBAAcBAQACAQEAAAEBAAAAAA==",
        "1,1": "AAQAAQAAAQEAAgEBAAABAQAAAQEAAAEBAAIBAQABAQEAAgEBAAEBAQAAAQEAAwEBAAABAQABAQEAAQEBAAAAAAADAQEAAwEBAAMBAQABAQEAAwEBAAEBAQAAAQEAAwEBAAABAQABAQEABwEBAAABAQAAAQEAAAEBAAYBAQAAAAAABgEBAAABAQABAQEAAQEBAAEBAQAAAQEAAQEBAAMBAQAHAQEAAAEBAAIBAQACAQEAAQEBAAEBAQAAAQEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=="
      }
    },
    {
      "uuid": "ab4d8519-63ce-4779-8ddf-9a5fb7edabce",
      "name": "Walls",
      "Transform2D": {},
      "TileMap": { "tile_set": "{{Asset:Assets/Walls.tileset}}", "layer": -1, "material": "{{Asset:Assets/DuskWalls.mat2d}}" },
      "cells": {
        "0,0": "AAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAIBAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgEAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAABAAAAAQAAAAEAAAQBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIBAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgEAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIBAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAQAABAEAAAQBAAACAQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAEAAAQBAAAEAQAAAgEAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQBAAAEAQAABAEAAAIBAAAAAQAAAAAAAAAAAAAAAAAAAgEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAQAAAAEAAAAAAAAAAAAAAAAAAAIBAAACAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgEAAAABAAAAAAAAAAAAAAAAAAAEAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIBAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACAQAAAgEAAAIBAAAAAAAAAAAAAAAAAAACAQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAQAAAAAAAAAAAAAAAA==",
        "0,1": "AAACAQAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA==",
        "1,0": "AAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAAAAAAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAACAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAQAAAgEAAAIBAAACAQAAAAAAAAAAAAAAAAAAAAAAAAABAAACAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAACAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAACAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAABAAAAAAAAAAAAAAAAAAAAAQAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAQAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAEAAAAAAAAAAAAAAAAAAAABAAACAQAAAAAAAAAAAAAAAAAAAAEAAAABAAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAgEAAAAAAAAAAAAAAAAAAAQBAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAA==",
        "1,1": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAIBAAAAAAAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAAAAQAAAAEAAAABAAACAQAAAAAAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAIBAAACAQAAAgEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=="
      },
      "scripts": [
        { "type": "{{Namespace}}.Arena" },
        { "type": "{{Namespace}}.WallEdges", "Tops": "5fdc18f4-7cfd-4a3e-b5ad-0beb77601d69" },
        { "type": "{{Namespace}}.WayField", "Goal": "6dd3147e-acf5-4221-bf53-bb38359b6d3d" },
        { "type": "{{Namespace}}.Dusk", "Materials": ["{{Asset:Assets/Dusk.mat2d}}", "{{Asset:Assets/DuskWalls.mat2d}}", "{{Asset:Assets/DuskTops.mat2d}}"] }
      ]
    },
    {
      "uuid": "5fdc18f4-7cfd-4a3e-b5ad-0beb77601d69",
      "name": "Tops of the walls",
      "Transform2D": { "y": -30 },
      "TileMap": { "tile_set": "{{Asset:Assets/WallTops.tileset}}", "layer": 1, "material": "{{Asset:Assets/DuskTops.mat2d}}" }
    },
    {
      "uuid": "129a9691-3c44-4de9-9bb9-5384271fb6c9",
      "name": "Well",
      "Transform2D": { "x": 1392, "y": 912 },
      "Collider2D": { "shape": "circle", "radius": 124 },
      "Sprite": { "texture": "{{Asset:Assets/Well.png}}", "pivot_y": 0.5278, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [{ "type": "{{Namespace}}.Depth", "StandsStill": true }]
    },
    {
      "uuid": "a331b5ec-72b8-40f4-8aa5-892d5093ee44",
      "parent": "129a9691-3c44-4de9-9bb9-5384271fb6c9",
      "name": "Shadow",
      "Transform2D": { "x": 26, "y": 14 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.6 }, "width": 370, "height": 330, "layer": -7 }
    },
    {
      "uuid": "05df0877-5603-4bec-bd2f-3de62e734554",
      "parent": "129a9691-3c44-4de9-9bb9-5384271fb6c9",
      "name": "Waves on the water",
      "Transform2D": { "y": -12 },
      "Sprite": { "texture": "{{Asset:Assets/Ripple.png}}", "tint": { "r": 0.62, "g": 0.85, "b": 0.95, "a": 0.3 }, "width": 215, "height": 215, "order": 0.1, "blend": "additive" },
      "scripts": [{ "type": "{{Namespace}}.Passing", "SeenTime": 3.2, "FromSize": 0.42, "ToSize": 0.92, "Again": true }]
    },
    { "uuid": "1be63a30-6ac9-4e54-9142-8defab10b40f", "name": "Hatch 1", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 336, "y": 336 } },
    { "uuid": "1030f2e3-63f0-4a55-abec-3bbff02031bc", "name": "Hatch 2", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 1488, "y": 336 } },
    { "uuid": "584c2e44-e9f2-490e-936d-581323c2f4dd", "name": "Hatch 3", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 2640, "y": 336 } },
    { "uuid": "8fb218c5-411a-4075-ba49-47f2afe8089b", "name": "Hatch 4", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 336, "y": 1488 } },
    { "uuid": "7ab66ff2-ddb6-4bac-8673-47623a9e5a44", "name": "Hatch 5", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 1488, "y": 1488 } },
    { "uuid": "37363fb1-a191-404f-acb0-3d4d230b3c6c", "name": "Hatch 6", "instance": "{{Asset:scenes/hatch.json}}", "Transform2D": { "x": 2640, "y": 1488 } },
    { "uuid": "07e3eaf4-7e57-479d-bd4c-587ffd191466", "name": "Lamp 1", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 1008, "y": 432 } },
    { "uuid": "9d1eb4ca-864a-4538-8bcd-e129110ad143", "name": "Lamp 2", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 2064, "y": 432 } },
    { "uuid": "b110dd05-8fa1-4e07-a204-778076077981", "name": "Lamp 3", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 528, "y": 1296 } },
    { "uuid": "f5783439-1092-4729-a3ff-c7d618e72f8f", "name": "Lamp 4", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 2448, "y": 1296 } },
    { "uuid": "4abdaefd-3571-4847-851a-503b8e2070ee", "name": "Lamp 5", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 1200, "y": 1488 } },
    { "uuid": "98f74b6d-d437-4e96-b3f5-c44075ed5d62", "name": "Lamp 6", "instance": "{{Asset:scenes/lamp.json}}", "Transform2D": { "x": 1776, "y": 1488 } },
    { "uuid": "b658c043-d35c-4728-9086-ec6e13f396e6", "name": "Firefly 1", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 816, "y": 336 } },
    { "uuid": "f85d305f-1d88-4582-ba35-357543d98634", "name": "Firefly 2", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 1776, "y": 297.6 } },
    { "uuid": "40b4d19e-3878-418e-b96e-bdeb59f02d29", "name": "Firefly 3", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 2160, "y": 566.4 } },
    { "uuid": "20eca246-11b7-4431-969a-f90520059ce9", "name": "Firefly 4", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 432, "y": 854.4 } },
    { "uuid": "c9efad2a-9848-45e0-a42b-1d433c090a03", "name": "Firefly 5", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 374.4, "y": 1296 } },
    { "uuid": "dbd1e65c-a86c-4458-9883-6fe03193085f", "name": "Firefly 6", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 912, "y": 1507.2 } },
    { "uuid": "565ed697-383d-41c0-b748-42e5059cf1c5", "name": "Firefly 7", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 1152, "y": 528 } },
    { "uuid": "ef8666c1-24c1-400e-b4f1-6c728e5f6a15", "name": "Firefly 8", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 1929.6, "y": 1219.2 } },
    { "uuid": "7f722ebc-4721-4320-8ccb-fc67344cd528", "name": "Firefly 9", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 2601.6, "y": 1334.4 } },
    { "uuid": "a8a7ff9d-5a16-4bcd-92f7-a8bba2415d0c", "name": "Firefly 10", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 2486.4, "y": 336 } },
    { "uuid": "c9cec011-0926-4c6d-98d0-ea9b9cce133b", "name": "Firefly 11", "instance": "{{Asset:scenes/firefly.json}}", "Transform2D": { "x": 1833.6, "y": 585.6 } },
    {
      "uuid": "6dd3147e-acf5-4221-bf53-bb38359b6d3d",
      "name": "Machine",
      "groups": ["player"],
      "Transform2D": { "x": 1392, "y": 1200, "interpolate": true },
      "RigidBody2D": { "gravity_scale": 0, "fixed_rotation": true, "can_sleep": false },
      "Collider2D": { "shape": "circle", "radius": 28, "friction": 0, "collision_layer": 2, "collision_mask": 1 },
      "scripts": [
        { "type": "{{Namespace}}.Life" },
        { "type": "{{Namespace}}.Machine" },
        { "type": "{{Namespace}}.Aim", "Head": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47", "Crosshair": "{{Asset:Assets/Crosshair.png}}" },
        { "type": "{{Namespace}}.Gun", "Shots": "5fd54926-6bb7-401d-b702-4e8fc4ea1a08" },
        { "type": "{{Namespace}}.Depth" }
      ],
      "connections": [
        { "on": "Machine.Dashed", "to": "545e874b-14dd-4969-9c24-935dde64d5ee", "call": "AudioPlayer.Play" },
        { "on": "Machine.Dashed", "to": "6bdc9901-943a-4aef-a66a-96cff2e5f793", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Machine.TookHeart", "to": "76ba7332-9d5f-4591-949e-763574179af4", "call": "AudioPlayer.Play" },
        { "on": "Machine.TookHeart", "to": "12086821-a2f6-4563-aca1-353820a3445c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Machine.TookBolt", "to": "c04aaaf2-62bb-4f80-b48a-60738196e1b0", "call": "AudioPlayer.Play" },
        { "on": "Machine.TookBolt", "to": "12086821-a2f6-4563-aca1-353820a3445c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Gun.Fired", "to": "8c4e7e9d-feba-4d58-a684-6f7c891eb965", "call": "{{Namespace}}.RisingSound.Play" },
        { "on": "Gun.Fired", "to": "9ce9adf8-4544-4442-b1f0-856fb96f2c3e", "call": "{{Namespace}}.Pool.ShowTowards", "with": { "at": { "from": "Place" }, "way": { "from": "Way" } } },
        { "on": "Gun.Fired", "to": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47", "call": "{{Namespace}}.Kick.Against", "with": { "way": { "from": "Way" } } },
        { "on": "Gun.Fired", "to": "6845f135-865b-49db-8d5a-79d53ff735f6", "call": "{{Namespace}}.FollowCamera.Push", "with": { "way": { "from": "Way" }, "strength": -4 } },
        { "on": "Life.Changed", "to": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "call": "{{Namespace}}.HeartsShown.Show", "with": { "left": { "from": "Left" } } },
        { "on": "Life.Hit", "to": "148b26e3-2138-49d0-b322-996b610c0d1d", "call": "AudioPlayer.Play" },
        { "on": "Life.Hit", "to": "556b9d2e-2269-4b6c-a6fd-fd06b08b4d27", "call": "{{Namespace}}.Flash.Show" },
        { "on": "Life.Hit", "to": "6845f135-865b-49db-8d5a-79d53ff735f6", "call": "{{Namespace}}.FollowCamera.Shake", "with": { "strength": 16 } },
        { "on": "Life.Hit", "to": "6845f135-865b-49db-8d5a-79d53ff735f6", "call": "{{Namespace}}.RedEdges.Show" },
        { "on": "Life.Hit", "to": "383dc6c5-ca93-49b5-bf0b-2ad43d5813eb", "call": "{{Namespace}}.Score.Break" },
        { "on": "Life.Hit", "to": "12086821-a2f6-4563-aca1-353820a3445c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Life.Ended", "to": "cc2ff942-e356-49ba-9035-59bae4e80733", "call": "AudioPlayer.Play" },
        { "on": "Life.Ended", "to": "6bdc9901-943a-4aef-a66a-96cff2e5f793", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Life.Ended", "to": "a01db849-b21c-452f-b853-7c49741f46a3", "call": "{{Namespace}}.Bursts.Throw", "with": { "at": { "from": "Place" }, "way": { "from": "Way" }, "tin": { "R": 0.93, "G": 0.9, "B": 0.82, "A": 1 } } }
      ]
    },
    {
      "uuid": "5d60d842-ad9d-44d9-a34f-c696a47ca93a",
      "parent": "6dd3147e-acf5-4221-bf53-bb38359b6d3d",
      "name": "Shadow",
      "Transform2D": { "x": 5, "y": 5 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.55 }, "width": 84, "height": 68, "layer": -6 }
    },
    {
      "uuid": "6c9b22bf-9e90-43f0-b9c0-b7bed059d8d2",
      "parent": "6dd3147e-acf5-4221-bf53-bb38359b6d3d",
      "name": "Long shadow",
      "Transform2D": { "x": -6, "y": -3, "rotation": 0.505 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.3 }, "width": 170, "height": 66, "pivot_x": 0.16, "layer": -6 },
      "scripts": [{ "type": "{{Namespace}}.SunShadow" }]
    },
    {
      "uuid": "324cdabd-57e8-4fde-844d-28772e190b71",
      "parent": "6dd3147e-acf5-4221-bf53-bb38359b6d3d",
      "name": "Body",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Walk", "Look": "017a0a97-8d14-4b7f-a7a6-cd2e9129c8a6", "Step": 30, "Hop": 2, "Rock": 1 }]
    },
    {
      "uuid": "017a0a97-8d14-4b7f-a7a6-cd2e9129c8a6",
      "parent": "324cdabd-57e8-4fde-844d-28772e190b71",
      "name": "Cart",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Facing", "TurnTime": 0.07 }]
    },
    {
      "uuid": "d25721a0-8dfd-4842-8470-900d28dc8769",
      "parent": "017a0a97-8d14-4b7f-a7a6-cd2e9129c8a6",
      "name": "Picture",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Cart.png}}", "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47",
      "parent": "324cdabd-57e8-4fde-844d-28772e190b71",
      "name": "Head",
      "Transform2D": {},
      "scripts": [
        { "type": "{{Namespace}}.Facing", "TurnTime": 0.025, "TurnsAlong": "251d77bf-a6ca-44b6-af2b-f946821870a4" },
        { "type": "{{Namespace}}.Kick" }
      ]
    },
    {
      "uuid": "f40b2c73-a2d3-403c-9078-6fba4556bd98",
      "parent": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47",
      "name": "Picture",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Machine.png}}", "order": 0.1, "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "556b9d2e-2269-4b6c-a6fd-fd06b08b4d27",
      "parent": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47",
      "name": "Flash",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Machine.png}}", "visible": false, "order": 0.2, "blend": "additive" },
      "scripts": [{ "type": "{{Namespace}}.Flash", "SeenTime": 0.2, "BlinksASecond": 7, "Blinks": "6dd3147e-acf5-4221-bf53-bb38359b6d3d" }]
    },
    {
      "uuid": "78a9723d-7511-4d74-a33e-cc2d85e2ff38",
      "parent": "7f88c9ef-f4f2-4c4a-bb2d-1813f7d09d47",
      "name": "Lights",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/MachineLights.png}}", "order": 0.3 },
      "scripts": [{ "type": "{{Namespace}}.MachineLights", "Machine": "6dd3147e-acf5-4221-bf53-bb38359b6d3d" }],
      "connections": [
        { "on": "MachineLights.Ready", "to": "b47c787c-0a69-4952-b11b-c245ba2a9088", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "251d77bf-a6ca-44b6-af2b-f946821870a4",
      "parent": "6dd3147e-acf5-4221-bf53-bb38359b6d3d",
      "name": "Head lamp",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Glow", "Color": { "R": 0.86, "G": 0.97, "B": 1, "A": 1 }, "Strength": 0.95, "Reach": 5.5, "Forwards": 0.72 }]
    },
    {
      "uuid": "5fd54926-6bb7-401d-b702-4e8fc4ea1a08",
      "name": "Shots",
      "scripts": [
        { "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/shot.json}}", "Count": 40 },
        { "type": "{{Namespace}}.Shots" }
      ],
      "connections": [
        { "on": "Shots.Hit", "to": "0ce37ad8-afb9-4f2f-8c03-ecbdcd6133c3", "call": "{{Namespace}}.RisingSound.Play" },
        { "on": "Shots.Hit", "to": "383dc6c5-ca93-49b5-bf0b-2ad43d5813eb", "call": "{{Namespace}}.Score.CountHit" },
        { "on": "Shots.Landed", "to": "8b144477-9c75-4e34-8f54-cd2338f16d14", "call": "{{Namespace}}.RisingSound.Play" },
        { "on": "Shots.Landed", "to": "06a4929e-e165-46b0-99f9-f8bd80569f0c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } }
      ]
    },
    {
      "uuid": "40fb993b-fdf3-4e8a-ac34-1cd59167fe4c",
      "name": "Spit",
      "scripts": [
        { "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/spit.json}}", "Count": 20 },
        { "type": "{{Namespace}}.Shots" }
      ],
      "connections": [
        { "on": "Shots.Landed", "to": "06a4929e-e165-46b0-99f9-f8bd80569f0c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } }
      ]
    },
    {
      "uuid": "766b7d05-a505-4c70-87bd-3476ad513a4f",
      "name": "Critters",
      "scripts": [
        {
          "type": "{{Namespace}}.Waves",
          "Mouse": "{{Asset:scenes/mouse.json}}", "Toad": "{{Asset:scenes/toad.json}}", "Tortoise": "{{Asset:scenes/tortoise.json}}",
          "List": [
            { "Mice": 6, "Toads": 0, "Tortoises": 0, "Between": 0.9, "Hatches": 1 },
            { "Mice": 10, "Toads": 0, "Tortoises": 0, "Between": 0.6, "Hatches": 2 },
            { "Mice": 6, "Toads": 3, "Tortoises": 0, "Between": 0.7, "Hatches": 2 },
            { "Mice": 8, "Toads": 2, "Tortoises": 2, "Between": 0.7, "Hatches": 3 },
            { "Mice": 20, "Toads": 0, "Tortoises": 0, "Between": 0.32, "Hatches": 4 },
            { "Mice": 8, "Toads": 5, "Tortoises": 3, "Between": 0.5, "Hatches": 3 },
            { "Mice": 14, "Toads": 4, "Tortoises": 5, "Between": 0.45, "Hatches": 4 },
            { "Mice": 20, "Toads": 7, "Tortoises": 5, "Between": 0.35, "Hatches": 5 }
          ]
        }
      ],
      "connections": [
        { "on": "Waves.Begun", "to": "47ead7e1-a2af-43eb-919e-bf7cc158db2a", "call": "AudioPlayer.Play" },
        { "on": "Waves.Begun", "to": "1df2c23d-044b-47db-8e11-c37f9b8db005", "call": "{{Namespace}}.Announcer.Say", "with": { "number": { "from": "Number" } } },
        { "on": "Waves.Popped", "to": "94102a53-fca4-443d-93de-53f3215abf29", "call": "{{Namespace}}.RisingSound.Play" },
        { "on": "Waves.Popped", "to": "a01db849-b21c-452f-b853-7c49741f46a3", "call": "{{Namespace}}.Bursts.Throw", "with": { "at": { "from": "Place" }, "way": { "from": "Way" }, "tin": { "from": "Tin" } } },
        { "on": "Waves.Popped", "to": "6bdc9901-943a-4aef-a66a-96cff2e5f793", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Waves.Popped", "to": "12086821-a2f6-4563-aca1-353820a3445c", "call": "{{Namespace}}.Pool.Show", "with": { "at": { "from": "Place" } } },
        { "on": "Waves.Popped", "to": "6845f135-865b-49db-8d5a-79d53ff735f6", "call": "{{Namespace}}.FollowCamera.Shake", "with": { "strength": 5 } },
        { "on": "Waves.Popped", "to": "383dc6c5-ca93-49b5-bf0b-2ad43d5813eb", "call": "{{Namespace}}.Score.CountPoints", "with": { "points": { "from": "Points" }, "at": { "from": "Place" } } },
        { "on": "Waves.Popped", "to": "d7c104e1-616f-4bc8-911b-1922294f9c8a", "call": "{{Namespace}}.Drops.MayLeaveAt", "with": { "at": { "from": "Place" } } }
      ]
    },
    {
      "uuid": "d7c104e1-616f-4bc8-911b-1922294f9c8a",
      "name": "Things left behind",
      "scripts": [{ "type": "{{Namespace}}.Drops", "Heart": "{{Asset:scenes/heart.json}}", "Bolt": "{{Asset:scenes/bolt.json}}" }]
    },
    {
      "uuid": "ec6e690f-67e5-4f01-bb62-e6d9de632d89",
      "name": "Effects"
    },
    { "uuid": "6bdc9901-943a-4aef-a66a-96cff2e5f793", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Smoke", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/smoke.json}}", "Count": 14 }] },
    { "uuid": "9ce9adf8-4544-4442-b1f0-856fb96f2c3e", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Flashes", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/muzzle.json}}", "Count": 4 }] },
    { "uuid": "06a4929e-e165-46b0-99f9-f8bd80569f0c", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Sparks", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/spark.json}}", "Count": 14 }] },
    { "uuid": "12086821-a2f6-4563-aca1-353820a3445c", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Ripples", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/ripple.json}}", "Count": 8 }] },
    { "uuid": "995abaaa-3c14-4f6f-8939-d1ec4e31efad", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Numbers", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/points.json}}", "Count": 14 }] },
    { "uuid": "a01db849-b21c-452f-b853-7c49741f46a3", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Bursts", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/burst.json}}", "Count": 24 }, { "type": "{{Namespace}}.Bursts" }] },
    { "uuid": "48102e90-5781-498c-a883-d5e063caa2e1", "parent": "ec6e690f-67e5-4f01-bb62-e6d9de632d89", "name": "Ghosts", "scripts": [{ "type": "{{Namespace}}.Pool", "CopyOf": "{{Asset:scenes/ghost.json}}", "Count": 14 }, { "type": "{{Namespace}}.Ghosts", "Machine": "6dd3147e-acf5-4221-bf53-bb38359b6d3d", "Picture": "f40b2c73-a2d3-403c-9078-6fba4556bd98" }] },
    {
      "uuid": "d9a37d4a-22b5-4dab-8dc1-e436a5a0b8b1",
      "name": "Round",
      "scripts": [
        { "type": "{{Namespace}}.Round" },
        { "type": "{{Namespace}}.Quit" }
      ],
      "connections": [
        { "on": "Round.Over", "to": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2", "call": "{{Namespace}}.EndCard.Show", "with": { "points": { "from": "Points" }, "wave": { "from": "Wave" }, "seconds": { "from": "Seconds" } } }
      ]
    },
    {
      "uuid": "383dc6c5-ca93-49b5-bf0b-2ad43d5813eb",
      "name": "Score",
      "scripts": [{ "type": "{{Namespace}}.Score", "PointsText": "e60b2c50-afcb-41eb-a7e8-d8dba1e58da4", "TimesText": "f5557730-5920-4d2a-8c17-c2f97a84fdd9", "TimeLeft": "f90ea0e5-101c-4531-a24a-1761b2b5a086", "Numbers": "995abaaa-3c14-4f6f-8939-d1ec4e31efad" }],
      "connections": [
        { "on": "Score.Raised", "to": "6bc3bd48-1018-4a78-97cf-35eccfa8ab09", "call": "{{Namespace}}.RisingSound.Play" }
      ]
    },
    { "uuid": "8c4e7e9d-feba-4d58-a684-6f7c891eb965", "name": "Sound: shot", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Shot.wav}}", "volume_db": -15 }, "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 1.2 }] },
    { "uuid": "0ce37ad8-afb9-4f2f-8c03-ecbdcd6133c3", "name": "Sound: hit", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Hit.wav}}", "volume_db": -13 }, "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 2 }] },
    { "uuid": "8b144477-9c75-4e34-8f54-cd2338f16d14", "name": "Sound: land", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Land.wav}}", "volume_db": -20 }, "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 2 }] },
    { "uuid": "94102a53-fca4-443d-93de-53f3215abf29", "name": "Sound: pop", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Pop.wav}}", "volume_db": -8 }, "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 2.5 }] },
    { "uuid": "cccb04f7-7b14-4eb3-9d9f-b3a77d85947e", "name": "Sound: rattle", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Rattle.wav}}", "volume_db": -9 } },
    { "uuid": "3fffdb18-a59f-41ae-920d-99d9845f3914", "name": "Sound: hatch", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Hatch.wav}}", "volume_db": -9 } },
    { "uuid": "545e874b-14dd-4969-9c24-935dde64d5ee", "name": "Sound: dash", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Dash.wav}}", "volume_db": -8 } },
    { "uuid": "148b26e3-2138-49d0-b322-996b610c0d1d", "name": "Sound: hurt", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Hurt.wav}}", "volume_db": -4 } },
    { "uuid": "cc2ff942-e356-49ba-9035-59bae4e80733", "name": "Sound: broken", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Broken.wav}}", "volume_db": -3 } },
    { "uuid": "76ba7332-9d5f-4591-949e-763574179af4", "name": "Sound: heart", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Heart.wav}}", "volume_db": -7 } },
    { "uuid": "c04aaaf2-62bb-4f80-b48a-60738196e1b0", "name": "Sound: bolt", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Bolt.wav}}", "volume_db": -6 } },
    { "uuid": "b47c787c-0a69-4952-b11b-c245ba2a9088", "name": "Sound: ready", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Ready.wav}}", "volume_db": -18 } },
    { "uuid": "6bc3bd48-1018-4a78-97cf-35eccfa8ab09", "name": "Sound: raised", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Raised.wav}}", "volume_db": -12 }, "scripts": [{ "type": "{{Namespace}}.RisingSound", "Soon": 4 }] },
    { "uuid": "47ead7e1-a2af-43eb-919e-bf7cc158db2a", "name": "Sound: wave", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wave.wav}}", "volume_db": -9 } },
    { "uuid": "9ab682c2-875e-41e6-8f31-31845935f60c", "name": "Sound: waltz", "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Waltz.wav}}", "volume_db": -20, "autoplay": true, "loop": true }, "scripts": [{ "type": "{{Namespace}}.Music" }] },
    {
      "uuid": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Interface",
      "CanvasLayer": {},
      "Control": { "theme": "{{Asset:Assets/Theme.json}}", "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" }
    },
    {
      "uuid": "68994ff4-acf6-4de0-a665-c96e48eeb51b",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Score shown",
      "Control": { "position": "anchored", "anchor_left": 1, "anchor_right": 1, "offset_left": -24, "offset_right": -24, "offset_top": 14, "grow_horizontal": "begin", "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "right", "separation": 2 }
    },
    {
      "uuid": "e60b2c50-afcb-41eb-a7e8-d8dba1e58da4",
      "parent": "68994ff4-acf6-4de0-a665-c96e48eeb51b",
      "name": "Points",
      "Control": { "type_variation": "Points", "mouse_filter": "ignore" },
      "Label": { "text": "0", "outline_color": { "r": 0.09, "g": 0.08, "b": 0.18, "a": 1 }, "outline_width": 3 }
    },
    {
      "uuid": "f5557730-5920-4d2a-8c17-c2f97a84fdd9",
      "parent": "68994ff4-acf6-4de0-a665-c96e48eeb51b",
      "name": "Times",
      "Control": { "type_variation": "Times", "mouse_filter": "ignore" },
      "Label": { "text": "", "outline_color": { "r": 0.09, "g": 0.08, "b": 0.18, "a": 1 }, "outline_width": 3 }
    },
    {
      "uuid": "f90ea0e5-101c-4531-a24a-1761b2b5a086",
      "parent": "68994ff4-acf6-4de0-a665-c96e48eeb51b",
      "name": "Time for the chain",
      "Control": { "visible": false, "width": { "mode": "fixed", "value": 130 }, "height": { "mode": "fixed", "value": 8 }, "mouse_filter": "ignore" },
      "ProgressBar": { "value": 0, "show_percentage": false }
    },
    {
      "uuid": "1df2c23d-044b-47db-8e11-c37f9b8db005",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Announcer",
      "Control": { "type_variation": "Wave", "position": "anchored", "anchor_left": 0.5, "anchor_right": 0.5, "anchor_top": 0.2, "anchor_bottom": 0.2, "grow_horizontal": "both", "grow_vertical": "both", "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none", "outline_color": { "r": 0.09, "g": 0.08, "b": 0.18, "a": 1 }, "outline_width": 4 },
      "Appearance": {},
      "scripts": [{ "type": "{{Namespace}}.Announcer", "Kept": "10630e2c-4756-416f-95ef-431f74cefa33" }]
    },
    {
      "uuid": "e8303890-7d6b-4fba-bb1b-567828f11eae",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Hint",
      "Control": { "type_variation": "Plate", "position": "anchored", "anchor_left": 0.5, "anchor_right": 0.5, "anchor_top": 1, "anchor_bottom": 1, "offset_top": -26, "offset_bottom": -26, "grow_horizontal": "both", "grow_vertical": "begin", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "Appearance": {},
      "scripts": [{ "type": "{{Namespace}}.Hint", "Text": "ccd80d90-0b7d-4a8f-a0c8-560b4bf89f19" }]
    },
    {
      "uuid": "ccd80d90-0b7d-4a8f-a0c8-560b4bf89f19",
      "parent": "e8303890-7d6b-4fba-bb1b-567828f11eae",
      "name": "Words",
      "Control": { "type_variation": "Hint" },
      "Label": { "text": "Move, aim and shoot", "wrap": "none" }
    },
    {
      "uuid": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "End card",
      "Control": { "width": { "mode": "fixed", "value": 440 }, "type_variation": "Card" },
      "Popup": { "close_on_click_outside": false, "veil": { "r": 0.05, "g": 0.04, "b": 0.14, "a": 0.6 } },
      "PanelContainer": {},
      "BoxContainer": { "alignment_x": "center", "separation": 10 },
      "scripts": [{ "type": "{{Namespace}}.EndCard", "PointsText": "58435b40-4c1e-48f7-b267-d4f0fc762780", "Result": "f166d441-b3d0-4f52-a81e-8b7665579351", "BestText": "fb689108-ac5f-4072-9fa7-64dc694d25e8", "AgainButton": "b4211e00-c450-45de-8245-2026ce9e5ec2" }]
    },
    {
      "uuid": "f1b8fc51-c7f0-4143-90a3-2429ae80c303",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Title",
      "Control": { "type_variation": "Heading" },
      "Label": { "text": "Run down!" }
    },
    {
      "uuid": "58435b40-4c1e-48f7-b267-d4f0fc762780",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Points",
      "Control": { "type_variation": "Points" },
      "Label": { "text": "0" }
    },
    {
      "uuid": "f166d441-b3d0-4f52-a81e-8b7665579351",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Result",
      "Control": { "type_variation": "Body" },
      "Label": { "text": "Wave and time" }
    },
    {
      "uuid": "fb689108-ac5f-4072-9fa7-64dc694d25e8",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Best",
      "Control": { "type_variation": "Body" },
      "Label": { "text": "Your best" }
    },
    {
      "uuid": "9e048336-19ec-45ea-80de-69b0015dd339",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Space",
      "Control": { "height": { "mode": "fixed", "value": 8 } }
    },
    {
      "uuid": "b4211e00-c450-45de-8245-2026ce9e5ec2",
      "parent": "3e498ac9-2b40-4d4e-8ef9-3229bc5e40b2",
      "name": "Play again",
      "Control": { "type_variation": "Primary", "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 54 } },
      "Button": { "text": "Wind up again" },
      "Focus": {},
      "MouseCursor": { "shape": "pointing_hand" },
      "connections": [
        { "on": "Button.Pressed", "to": "d9a37d4a-22b5-4dab-8dc1-e436a5a0b8b1", "call": "{{Namespace}}.Round.StartAgain" }
      ]
    },
    {
      "uuid": "10630e2c-4756-416f-95ef-431f74cefa33",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Wave shown",
      "Control": { "type_variation": "Kept", "position": "anchored", "offset_left": 26, "offset_top": 60, "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none", "outline_color": { "r": 0.09, "g": 0.08, "b": 0.18, "a": 1 }, "outline_width": 3 }
    },
    {
      "uuid": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2",
      "parent": "a3ae1e7b-4706-4097-92d7-501330614348",
      "name": "Hearts",
      "Control": { "position": "anchored", "offset_left": 20, "offset_top": 16, "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "separation": 2 },
      "scripts": [{ "type": "{{Namespace}}.HeartsShown" }]
    },
    { "uuid": "e885bc99-837c-48a8-a9d4-6d2ef6c3c7ef", "parent": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "name": "Heart 1", "Control": { "width": { "mode": "fixed", "value": 40 }, "height": { "mode": "fixed", "value": 40 } }, "TextureRect": { "texture": "{{Asset:Assets/Hearts.png}}", "region": { "u0": 0, "v0": 0, "u1": 0.5, "v1": 1 } } },
    { "uuid": "75a0eee2-caef-428e-b90e-4ebee2f29379", "parent": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "name": "Heart 2", "Control": { "width": { "mode": "fixed", "value": 40 }, "height": { "mode": "fixed", "value": 40 } }, "TextureRect": { "texture": "{{Asset:Assets/Hearts.png}}", "region": { "u0": 0, "v0": 0, "u1": 0.5, "v1": 1 } } },
    { "uuid": "a12e9562-74d4-45ec-8dd4-5bd10e880874", "parent": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "name": "Heart 3", "Control": { "width": { "mode": "fixed", "value": 40 }, "height": { "mode": "fixed", "value": 40 } }, "TextureRect": { "texture": "{{Asset:Assets/Hearts.png}}", "region": { "u0": 0, "v0": 0, "u1": 0.5, "v1": 1 } } },
    { "uuid": "aeea3c89-c7ef-445b-afb0-ff421ece2db8", "parent": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "name": "Heart 4", "Control": { "width": { "mode": "fixed", "value": 40 }, "height": { "mode": "fixed", "value": 40 } }, "TextureRect": { "texture": "{{Asset:Assets/Hearts.png}}", "region": { "u0": 0, "v0": 0, "u1": 0.5, "v1": 1 } } },
    { "uuid": "ae727ccb-ca2e-43e3-b231-c3055365ce3f", "parent": "1c7a5432-4e92-4c96-b561-cea9ec49f5e2", "name": "Heart 5", "Control": { "width": { "mode": "fixed", "value": 40 }, "height": { "mode": "fixed", "value": 40 } }, "TextureRect": { "texture": "{{Asset:Assets/Hearts.png}}", "region": { "u0": 0, "v0": 0, "u1": 0.5, "v1": 1 } } }
  ]
}
