{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Toad",
      "groups": ["critters"],
      "Transform2D": { "interpolate": true },
      "RigidBody2D": { "gravity_scale": 0, "fixed_rotation": true, "can_sleep": false },
      "Collider2D": { "shape": "circle", "radius": 28, "density": 1.5, "friction": 0, "collision_layer": 4, "collision_mask": 5 },
      "scripts": [
        { "type": "{{Namespace}}.Life", "Most": 4, "SafeTime": 0 },
        { "type": "{{Namespace}}.Critter", "Points": 30, "Tin": { "R": 0.761, "G": 0.227, "B": 0.471, "A": 1 }, "Speed": 2.6, "SpeedUpTime": 0.18, "Weave": 10, "StayAway": 4.6, "Apart": 1.6, "Touch": 0.66, "KnockedBack": 150, "Pushes": 520 },
        { "type": "{{Namespace}}.Spitter", "Body": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd" },
        { "type": "{{Namespace}}.Depth" }
      ],
      "connections": [
        { "on": "Life.Hit", "to": "0868bec0-523b-492f-a227-535a6161d506", "call": "{{Namespace}}.Critter.KnockBack", "with": { "way": { "from": "Way" } } },
        { "on": "Life.Hit", "to": "5df9f27c-5259-4a39-b79b-80b6497c14b9", "call": "{{Namespace}}.Walk.Give" },
        { "on": "Life.Hit", "to": "56147557-d9e1-458a-acd3-10e54ac9f6c8", "call": "{{Namespace}}.Flash.Show" },
        { "on": "Spitter.Swelled", "to": "519b6f3c-6645-467e-b7f8-be3dcb72f38c", "call": "{{Namespace}}.RisingSound.Play" },
        { "on": "Spitter.Spat", "to": "a2fb16f0-b4ff-49f5-9b63-90bb77425947", "call": "{{Namespace}}.RisingSound.Play" }
      ]
    },
    {
      "uuid": "ac0c68a8-a98c-4247-9f65-0fc120477e23",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Shadow",
      "Transform2D": { "x": 5, "y": 5 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.5 }, "width": 74, "height": 59.2, "layer": -6 }
    },
    {
      "uuid": "b1ef4f72-1449-4eca-a941-b2a64e665267",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Long shadow",
      "Transform2D": { "x": -6, "y": -3, "rotation": 0.505 },
      "Sprite": { "texture": "{{Asset:Assets/Shadow.png}}", "tint": { "r": 1, "g": 1, "b": 1, "a": 0.3 }, "width": 140.6, "height": 59.2, "pivot_x": 0.16, "layer": -6 },
      "scripts": [{ "type": "{{Namespace}}.SunShadow" }]
    },
    {
      "uuid": "5df9f27c-5259-4a39-b79b-80b6497c14b9",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Body",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Walk", "Look": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd", "Step": 62, "Hop": 16, "Rock": 0 }]
    },
    {
      "uuid": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd",
      "parent": "5df9f27c-5259-4a39-b79b-80b6497c14b9",
      "name": "Look",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Facing", "TurnTime": 0.1 }]
    },
    {
      "uuid": "30ec0a5c-8d63-4169-a895-e0c0b54eb495",
      "parent": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd",
      "name": "Picture",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Toad.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "material": "{{Asset:Assets/Dusk.mat2d}}" }
    },
    {
      "uuid": "56147557-d9e1-458a-acd3-10e54ac9f6c8",
      "parent": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd",
      "name": "Flash",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/Toad.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "visible": false, "order": 0.1, "blend": "additive" },
      "scripts": [{ "type": "{{Namespace}}.Flash" }]
    },
    {
      "uuid": "f4acf426-9b5a-4d8f-aa68-9d51bf82b595",
      "parent": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd",
      "name": "Eyes that glow",
      "Transform2D": { "y": -8 },
      "Sprite": { "texture": "{{Asset:Assets/ToadLights.png}}", "region": { "u1": 0.125, "v1": 0.3333 }, "order": 0.2 }
    },
    {
      "uuid": "76b31d06-2f92-4349-ad1f-16df8f03181c",
      "parent": "5df9f27c-5259-4a39-b79b-80b6497c14b9",
      "name": "Key",
      "Transform2D": {},
      "Sprite": { "texture": "{{Asset:Assets/Key.png}}", "width": 40, "height": 40, "order": 0.3, "material": "{{Asset:Assets/Dusk.mat2d}}" },
      "scripts": [{ "type": "{{Namespace}}.WindUpKey", "Look": "c0f9defb-bdbe-4b69-ad29-81cb68010fcd", "Behind": 8, "Up": 19, "TurnsAMinute": 80 }]
    },
    {
      "uuid": "9a29facf-3da3-4e8b-8905-b24c6b5ad2b0",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Glow of the eyes",
      "Transform2D": {},
      "scripts": [{ "type": "{{Namespace}}.Glow", "Color": { "R": 1, "G": 0.69, "B": 0.314, "A": 1 }, "Strength": 0.4, "Reach": 1.3 }]
    },
    {
      "uuid": "519b6f3c-6645-467e-b7f8-be3dcb72f38c",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Sound: swell",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Swell.wav}}", "volume_db": -13 },
      "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 2 }]
    },
    {
      "uuid": "a2fb16f0-b4ff-49f5-9b63-90bb77425947",
      "parent": "0868bec0-523b-492f-a227-535a6161d506",
      "name": "Sound: spit",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Spit.wav}}", "volume_db": -10 },
      "scripts": [{ "type": "{{Namespace}}.RisingSound", "HalfTones": 0, "Stray": 2 }]
    }
  ]
}
