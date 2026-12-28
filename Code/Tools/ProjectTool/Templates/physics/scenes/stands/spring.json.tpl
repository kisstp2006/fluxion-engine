{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Spring",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Spring", "About": "The arm lies there, and the spring in its hinge wants to stand it up. Let it loose, and look at the bow the ball flies.", "Source": "Game/HingeSpring.cs, on the arm in scenes/stands/spring.json: with more Stiffness the ball flies over the basket.", "Distance": 7.2, "Middle": 0.2 },
        { "type": "{{Namespace}}.Experiment", "Does": "Let the arm loose" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6", "call": "{{Namespace}}.HingeSpring.LetLoose" },
        { "on": "Experiment.Started", "to": "b26072fb-5664-4e55-88a8-b24715418105", "call": "AudioPlayer.Play" },
        { "on": "Experiment.GoesBack", "to": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6", "call": "{{Namespace}}.HingeSpring.Hold" }
      ]
    },
    {
      "uuid": "b49f1472-3858-483e-8f80-0b3df9f5cbb5",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "77f8ae5e-e5a8-47e5-888e-a8ce3fde4eda",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Spring.png}}", "size": { "x": 2.04103, "y": 2.04103, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "b26072fb-5664-4e55-88a8-b24715418105",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Frame",
      "Transform3D": { "position": { "x": -0.55, "y": 0, "z": -0.3 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Catapult frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "static" },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.045, "z": 0.4 }, "offset": { "x": -0.6, "y": 0.045, "z": 0 }, "collision_mask": 0, "collision_layer": 0 },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Spring.wav}}", "volume_db": -4 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Arm",
      "Transform3D": { "position": { "x": -0.55, "y": 0.62, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": 0.12963, "w": 0.99156 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Arm.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "RigidBody3D": { "can_sleep": false },
      "Collider3D": { "extents": { "x": 1.15, "y": 0.045, "z": 0.13 }, "offset": { "x": -0.75, "y": 0, "z": 0 }, "density": 260 },
      "Joint3D": { "kind": "hinge", "connected": "b26072fb-5664-4e55-88a8-b24715418105", "rotation": { "x": 0, "y": 0, "z": 0, "w": 1 }, "connected_position": { "x": 0, "y": 0.62, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": 0, "w": 1 }, "limit_twist": true, "twist_lower": -0.95, "twist_upper": 0.26 },
      "scripts": [ { "type": "{{Namespace}}.HingeSpring", "Rest": 0.26, "Loose": -1.6, "Stiffness": 225, "Damping": 6 } ]
    },
    {
      "uuid": "5d461802-b742-4c92-a9f1-ce4cc845594f",
      "parent": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "name": "Weight",
      "Transform3D": { "position": { "x": 0.3, "y": -0.08, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.15, "y": 0.15, "z": 0.18 }, "density": 260 }
    },
    {
      "uuid": "5fe75e5b-7dee-4a8a-855e-64b91d14a6bd",
      "parent": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "name": "Cup 1",
      "Transform3D": { "position": { "x": -1.83, "y": 0.12, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.02, "y": 0.07, "z": 0.17 }, "density": 60 }
    },
    {
      "uuid": "a8311ef6-ccaf-4306-aecd-188d5fa1266f",
      "parent": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "name": "Cup 2",
      "Transform3D": { "position": { "x": -1.41, "y": 0.12, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.02, "y": 0.07, "z": 0.17 }, "density": 60 }
    },
    {
      "uuid": "6f5f5786-50df-4880-9b3f-7805b5abc046",
      "parent": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "name": "Cup 3",
      "Transform3D": { "position": { "x": -1.62, "y": 0.12, "z": -0.21 } },
      "Collider3D": { "extents": { "x": 0.17, "y": 0.07, "z": 0.02 }, "density": 60 }
    },
    {
      "uuid": "5b21abc3-5495-44e3-a988-ffdca30d264b",
      "parent": "227d5728-43f3-4f53-9e9b-b4bcaa3bd9b6",
      "name": "Cup 4",
      "Transform3D": { "position": { "x": -1.62, "y": 0.12, "z": 0.21 } },
      "Collider3D": { "extents": { "x": 0.17, "y": 0.07, "z": 0.02 }, "density": 60 }
    },
    {
      "uuid": "95ea51eb-db8a-4036-882f-9c2c6ec525a2",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Ball",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -2.16954, "y": 0.40647, "z": -0.3 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "10ceb0ba-d4e1-4d67-a172-c5d2ac2860ac",
      "parent": "d2158690-3479-481f-ac2f-28fce08c208f",
      "name": "Basket",
      "Transform3D": { "position": { "x": 2.35, "y": 0, "z": -0.3 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Basket.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Basket wall.glb}}#mesh/0" }
    }
  ]
}
