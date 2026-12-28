{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "4932cf0c-265e-4c44-867b-197d329f083e",
      "name": "Mouse",
      "groups": ["critters"],
      "Transform2D": { "interpolate": true },
      "RigidBody2D": { "gravity_scale": 0, "fixed_rotation": true, "can_sleep": false },
      "Collider2D": { "shape": "circle", "radius": 22, "density": 1, "friction": 0, "collision_layer": 4, "collision_mask": 5 },
      "scripts": [
        { "type": "{{Namespace}}.Life", "Most": 2, "SafeTime": 0 },
        { "type": "{{Namespace}}.Critter", "Points": 10, "Tin": { "R": 0.91, "G": 0.478, "B": 0.208, "A": 1 }, "Speed": 4.1, "SpeedUpTime": 0.2, "Weave": 24, "StayAway": 0, "Apart": 0.85, "Touch": 0.6, "KnockedBack": 260, "Pushes": 480 },
        { "type": "{{Namespace}}.Depth" }
      ],
      "connections": [
        { "on": "Life.Hit", "to": "4932cf0c-265e-4c44-867b-197d329f083e", "call": "{{Namespace}}.Critter.KnockBack", "with": { "way": { "from": "Way" } } },
        { "on": "Life.Hit", "to": "f1f6f4e9-7da1-459e-84a1-df4944ce7955", "call": "{{Namespace}}.Walk.Give" },
        { "on": "Life.Hit", "to": "a8cccf70-c819-45c0-9a0d-65b6cfbe148b", "call": "{{Namespace}}.Flash.Show" }
      ]
    },
    {
      "uuid": "fcf4a317-b221-433d-b2d2-95d70b2297ff",
      "parent": "4932cf0c-265e-4c44-867b-197d329f083e",
      "name": "Shadow",
      "Transform2D": { "x": 5, "y": 5 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.5 }, "width": 62, "height": 49.6, "layer": -6 }
    },
    {
      "uuid": "67a7889a-04ed-482e-ba20-a813ec75f25b",
      "parent": "4932cf0c-265e-4c44-867b-197d329f083e",
      "name": "Long shadow",
      "Transform2D": { "x": -6, "y": -3, "rotation": 0.505 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.3 }, "width": 117.8, "height": 49.6, "pivot_x": 0.16, "layer": -6 },
      "scripts": [{ "type": "{{Namespace}}.SunShadow" }]
    },
    {
      "uuid": "f1f6f4e9-7da1-459e-84a1-df4944ce7955",
      "parent": "4932cf0c-265e-4c44-867b-197d329f083e",
      "name": "Body",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Walk", "Look": "59191d94-3df7-4cff-b93d-3dbb88a7b75e", "Step": 30, "Hop": 7, "Rock": 7 }]
    },
    {
      "uuid": "59191d94-3df7-4cff-b93d-3dbb88a7b75e",
      "parent": "f1f6f4e9-7da1-459e-84a1-df4944ce7955",
      "name": "Look",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Facing", "TurnTime": 0.07 }]
    },
    {
      "uuid": "348e1e8c-959c-4060-a32f-6a88ad16f870",
      "parent": "59191d94-3df7-4cff-b93d-3dbb88a7b75e",
      "name": "Picture",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Mouse.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "a8cccf70-c819-45c0-9a0d-65b6cfbe148b",
      "parent": "59191d94-3df7-4cff-b93d-3dbb88a7b75e",
      "name": "Flash",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Mouse.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "visible": false, "order": 0.1, "blend": "additive" },
      "scripts": [{ "type": "{{Namespace}}.Flash" }]
    },
    {
      "uuid": "85c17219-dc05-49d6-be1c-a37c3be57671",
      "parent": "59191d94-3df7-4cff-b93d-3dbb88a7b75e",
      "name": "Eyes that glow",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/MouseLights.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "order": 0.2 }
    },
    {
      "uuid": "784e561e-9ec5-4ef7-91cd-6f5671ba9ca3",
      "parent": "f1f6f4e9-7da1-459e-84a1-df4944ce7955",
      "name": "Key",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Key.png}}", "width": 38, "height": 38, "order": 0.3, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [{ "type": "{{Namespace}}.WindUpKey", "Look": "59191d94-3df7-4cff-b93d-3dbb88a7b75e", "Behind": 6, "Up": 17, "TurnsAMinute": 130 }]
    },
    {
      "uuid": "4f96c5f1-8ab6-4147-b94e-1d3b6e7d4b35",
      "parent": "4932cf0c-265e-4c44-867b-197d329f083e",
      "name": "Glow of the eyes",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.69, "B": 0.314, "A": 1 }, "Strength": 0.4, "Reach": 1.3 }]
    }
  ]
}
