{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Hinges",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Hinges", "About": "The door has a spring in its hinge, which closes it softly. The turnstile has a motor in its.", "Source": "Game/HingeSpring.cs and Game/Motor.cs push with ApplyTorque. In scenes/stands/hinges.json, turn the door's Damping down to 1.", "Distance": 6.8, "Middle": 0.12 },
        { "type": "{{Namespace}}.Experiment", "Does": "Push the door, switch the motor" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "fc45de19-9c32-4c38-b371-43da881110fc", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "86d75803-8039-4538-8770-ae8fc6fa7212", "call": "{{Namespace}}.Motor.Switch" },
        { "on": "Experiment.GoesBack", "to": "86d75803-8039-4538-8770-ae8fc6fa7212", "call": "{{Namespace}}.Motor.TurnOff" }
      ]
    },
    {
      "uuid": "9af47098-68ca-42ed-808c-f919cede087d",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "5c672478-b76a-434a-a22c-5d641c14ed49",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Hinges.png}}", "size": { "x": 2.05641, "y": 2.05641, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "69e0f6df-6b78-4772-a84f-2c84527b436b",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Door frame",
      "Transform3D": { "position": { "x": -2.35, "y": 0, "z": -0.45 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Door frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "static" }
    },
    {
      "uuid": "a81283e0-78ff-4305-a8db-dacb44ce010a",
      "parent": "69e0f6df-6b78-4772-a84f-2c84527b436b",
      "name": "Left post",
      "Transform3D": { "position": { "x": -0.13, "y": 0.89, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.08, "y": 0.89, "z": 0.1 } }
    },
    {
      "uuid": "9cc3071b-9ff4-4e2f-9dd3-0a1474de332f",
      "parent": "69e0f6df-6b78-4772-a84f-2c84527b436b",
      "name": "Right post",
      "Transform3D": { "position": { "x": 1.12, "y": 0.89, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.08, "y": 0.89, "z": 0.1 } }
    },
    {
      "uuid": "cb2c0985-a6b5-4469-b717-9ee6c9835cb4",
      "parent": "69e0f6df-6b78-4772-a84f-2c84527b436b",
      "name": "Lintel",
      "Transform3D": { "position": { "x": 0.495, "y": 1.84, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.78, "y": 0.085, "z": 0.12 } }
    },
    {
      "uuid": "fc45de19-9c32-4c38-b371-43da881110fc",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Door",
      "Transform3D": { "position": { "x": -2.35, "y": 0, "z": -0.45 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Door.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Brass.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 0.48, "y": 0.79, "z": 0.03 }, "offset": { "x": 0.5, "y": 0.82, "z": 0 }, "density": 180 },
      "Joint3D": { "kind": "hinge", "connected": "69e0f6df-6b78-4772-a84f-2c84527b436b", "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 }, "connected_rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 }, "limit_twist": true, "twist_lower": -1.9, "twist_upper": 1.9 },
      "scripts": [
        { "type": "{{Namespace}}.HingeSpring", "Stiffness": 12, "Damping": 7 },
        { "type": "{{Namespace}}.Kick", "Turn": [0, 11, 0] },
        { "type": "{{Namespace}}.Knocks" }
      ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -8 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "1401fdb4-0913-462a-aa05-a0ac1543306e",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Turnstile foot",
      "Transform3D": { "position": { "x": 1.3, "y": 0, "z": -0.45 } },
      "RigidBody3D": { "type": "static" },
      "Collider3D": { "shape": "cylinder", "radius": 0.13, "height": 0.1, "offset": { "x": 0, "y": 0.05, "z": 0 } }
    },
    {
      "uuid": "c23f36c8-5a0b-4782-ae52-fb0ee52c587a",
      "parent": "1401fdb4-0913-462a-aa05-a0ac1543306e",
      "name": "Ring",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ring.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Ring wall.glb}}#mesh/0" }
    },
    {
      "uuid": "86d75803-8039-4538-8770-ae8fc6fa7212",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Turnstile",
      "Transform3D": { "position": { "x": 1.3, "y": 0, "z": -0.45 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Turnstile.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "extents": { "x": 1.05, "y": 0.15, "z": 0.0225 }, "offset": { "x": 0, "y": 0.32, "z": 0 }, "density": 200, "friction": 0.2 },
      "Joint3D": { "kind": "hinge", "connected": "1401fdb4-0913-462a-aa05-a0ac1543306e", "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 }, "connected_rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "scripts": [ { "type": "{{Namespace}}.Motor", "IsOn": false, "Speed": 1.3, "Strength": 90, "Eagerness": 160 } ]
    },
    {
      "uuid": "6b2fbdea-b83a-4499-9079-2af01bed7bb6",
      "parent": "86d75803-8039-4538-8770-ae8fc6fa7212",
      "name": "Other paddles",
      "Transform3D": { "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } },
      "Collider3D": { "extents": { "x": 1.05, "y": 0.15, "z": 0.0225 }, "offset": { "x": 0, "y": 0.32, "z": 0 }, "density": 200, "friction": 0.2 }
    },
    {
      "uuid": "68cf97c9-ec07-4ee6-8ca3-c9bf408c8c8b",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 1",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 2.07036, "y": 0.16, "z": -0.09077 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    },
    {
      "uuid": "83ff0529-b9c2-43a1-bada-099a4c99d3d2",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 2",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.65923, "y": 0.16, "z": 0.32036 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    },
    {
      "uuid": "38e48c15-2d0f-42d8-a285-55cbb3357d6e",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 3",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.69896, "y": 0.16, "z": 0.15104 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    },
    {
      "uuid": "5fbe58a3-64f5-4362-8bc6-e391f2c4a9cd",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 4",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.52964, "y": 0.16, "z": -0.80923 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    },
    {
      "uuid": "9d606270-b1a0-48dc-b69b-e7c3a1f2a477",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 5",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.94077, "y": 0.16, "z": -1.22036 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    },
    {
      "uuid": "b975812c-e5e2-4330-9691-bc6055646104",
      "parent": "d3c07111-6867-47d2-96b7-cf5bb4c2ed61",
      "name": "Ball 6",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.90104, "y": 0.16, "z": -1.05104 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.25, "bounce": 0.35, "density": 120 }
    }
  ]
}
