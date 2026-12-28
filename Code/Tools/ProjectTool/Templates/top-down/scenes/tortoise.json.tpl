{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "6a2c14a4-7109-4bfe-b939-7390dd6bb090",
      "name": "Tortoise",
      "groups": ["critters"],
      "Transform2D": { "interpolate": true },
      "RigidBody2D": { "gravity_scale": 0, "fixed_rotation": true, "can_sleep": false },
      "Collider2D": { "shape": "circle", "radius": 38, "density": 4, "friction": 0, "collision_layer": 4, "collision_mask": 5 },
      "scripts": [
        { "type": "{{Namespace}}.Life", "Most": 9, "SafeTime": 0 },
        { "type": "{{Namespace}}.Critter", "Points": 50, "Tin": { "R": 0.788, "G": 0.227, "B": 0.208, "A": 1 }, "Speed": 1.75, "SpeedUpTime": 0.35, "Weave": 6, "StayAway": 0, "Apart": 1.25, "Touch": 0.78, "KnockedBack": 45, "Pushes": 760 },
        { "type": "{{Namespace}}.Depth" }
      ],
      "connections": [
        { "on": "Life.Hit", "to": "6a2c14a4-7109-4bfe-b939-7390dd6bb090", "call": "{{Namespace}}.Critter.KnockBack", "with": { "way": { "from": "Way" } } },
        { "on": "Life.Hit", "to": "a922f35a-31c1-469e-bd5c-5fdf2ad4cf2f", "call": "{{Namespace}}.Walk.Give" },
        { "on": "Life.Hit", "to": "f4e4cff5-787d-45a9-ab2b-3675c330e801", "call": "{{Namespace}}.Flash.Show" }
      ]
    },
    {
      "uuid": "afc02f3a-78f3-4fda-ad51-147cb71b1f43",
      "parent": "6a2c14a4-7109-4bfe-b939-7390dd6bb090",
      "name": "Shadow",
      "Transform2D": { "x": 5, "y": 5 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.5 }, "width": 98, "height": 78.4, "layer": -6 }
    },
    {
      "uuid": "b716d825-c314-4141-b884-c7185f2b817a",
      "parent": "6a2c14a4-7109-4bfe-b939-7390dd6bb090",
      "name": "Long shadow",
      "Transform2D": { "x": -6, "y": -3, "rotation": 0.505 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.3 }, "width": 186.2, "height": 78.4, "pivot_x": 0.16, "layer": -6 },
      "scripts": [{ "type": "{{Namespace}}.SunShadow" }]
    },
    {
      "uuid": "a922f35a-31c1-469e-bd5c-5fdf2ad4cf2f",
      "parent": "6a2c14a4-7109-4bfe-b939-7390dd6bb090",
      "name": "Body",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Walk", "Look": "caafdf13-5657-4b89-8ade-e08d8d321690", "Step": 46, "Hop": 3, "Rock": 5 }]
    },
    {
      "uuid": "caafdf13-5657-4b89-8ade-e08d8d321690",
      "parent": "a922f35a-31c1-469e-bd5c-5fdf2ad4cf2f",
      "name": "Look",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Facing", "TurnTime": 0.18 }]
    },
    {
      "uuid": "78ace91e-41f0-4bf7-84ad-62f32ae401e9",
      "parent": "caafdf13-5657-4b89-8ade-e08d8d321690",
      "name": "Picture",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Tortoise.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "f4e4cff5-787d-45a9-ab2b-3675c330e801",
      "parent": "caafdf13-5657-4b89-8ade-e08d8d321690",
      "name": "Flash",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Tortoise.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "visible": false, "order": 0.1, "blend": "additive" },
      "scripts": [{ "type": "{{Namespace}}.Flash" }]
    },
    {
      "uuid": "14f7def9-ea74-4f78-a106-8b561bf60895",
      "parent": "caafdf13-5657-4b89-8ade-e08d8d321690",
      "name": "Eyes that glow",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/TortoiseLights.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "order": 0.2 }
    },
    {
      "uuid": "8ade7a5c-33cc-4055-a7f1-cbf5ecaa2eec",
      "parent": "a922f35a-31c1-469e-bd5c-5fdf2ad4cf2f",
      "name": "Key",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Key.png}}", "width": 48, "height": 48, "order": 0.3, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [{ "type": "{{Namespace}}.WindUpKey", "Look": "caafdf13-5657-4b89-8ade-e08d8d321690", "Behind": 0, "Up": 26, "TurnsAMinute": 45 }]
    },
    {
      "uuid": "da5ffe2d-1641-419d-9d16-f6c6f3774b21",
      "parent": "6a2c14a4-7109-4bfe-b939-7390dd6bb090",
      "name": "Glow of the eyes",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.69, "B": 0.314, "A": 1 }, "Strength": 0.4, "Reach": 1.3 }]
    }
  ]
}
