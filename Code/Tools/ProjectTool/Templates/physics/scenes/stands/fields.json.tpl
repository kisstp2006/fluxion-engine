{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Fields",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Fields", "About": "In the frame nothing weighs anything. On the lanes a wind blows: it moves the light ball, the wooden one less, and the iron one not at all.", "Source": "Both are an Area3D with Game/Field.cs. In scenes/stands/fields.json, set the Weight of the one in the frame to -0.1.", "Distance": 7, "Middle": 0.15, "Climb": 0.68 },
        { "type": "{{Namespace}}.Experiment", "Does": "Switch the fan, nudge the things" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "3fd69c3c-1cda-41b0-9529-d8cfd9c467d0", "call": "{{Namespace}}.Field.Switch" },
        { "on": "Experiment.Started", "to": "5bc088cb-12ff-432f-a52c-76a6ed3c7bb2", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "d8fb9f63-fcba-47b4-b9e5-76d34211d690", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "d825c0ba-3f3f-4098-a868-a9e15379399a", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "5af16876-8197-40f1-a8bb-a56278f4f3e8", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "69bec58b-2421-406c-9d19-823e2482ef4a", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "4a08beab-f258-4d4e-9460-6cdad7c69651", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.GoesBack", "to": "3fd69c3c-1cda-41b0-9529-d8cfd9c467d0", "call": "{{Namespace}}.Field.Turn", "with": { "isOn": false } }
      ]
    },
    {
      "uuid": "07f5c2b1-3b03-4e86-9765-6b9c0e722be8",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "a5256288-03e1-47fb-9d29-478e674fc6a6",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Name",
      "Transform3D": { "position": { "x": -1.75, "y": 0, "z": 1.35 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Fields.png}}", "size": { "x": 1.90769, "y": 1.90769, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "57731f89-33f9-4344-9469-6eed0e92d572",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Frame",
      "Transform3D": { "position": { "x": -1.75, "y": 0, "z": -0.4 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Zone frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "a947211c-5e98-41af-9ac2-6df1300ffa6e",
      "parent": "57731f89-33f9-4344-9469-6eed0e92d572",
      "name": "Without weight",
      "Transform3D": { "position": { "x": 0, "y": 1.2, "z": 0 } },
      "Area3D": {},
      "Collider3D": { "extents": { "x": 1.2, "y": 1.2, "z": 1.1 }, "sensor": true },
      "scripts": [ { "type": "{{Namespace}}.Field", "Weight": 0, "Drag": 0.5 } ],
      "PrimitiveMesh3D": { "size": { "x": 2.38, "y": 2.38, "z": 2.18 } },
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Weightless.mat3d}}" }
    },
    {
      "uuid": "5bc088cb-12ff-432f-a52c-76a6ed3c7bb2",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating cube 1",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -2.35, "y": 1.75, "z": -0.2 }, "rotation": { "x": 0.24247, "y": -0.04915, "z": 0.19249, "w": 0.9496 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [0.35, -0.15, 0.1], "Turn": [0.5, 1.4, -0.45] } ]
    },
    {
      "uuid": "d8fb9f63-fcba-47b4-b9e5-76d34211d690",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating ball 2",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.2, "y": 1.9, "z": -0.7 }, "rotation": { "x": 0, "y": 0, "z": 0.19867, "w": 0.98007 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [-0.3, -0.2, 0.15], "Turn": [0.75, -1.2, -0.6] } ]
    },
    {
      "uuid": "d825c0ba-3f3f-4098-a868-a9e15379399a",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating brick 3",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": -1.65, "y": 1.15, "z": 0.05 }, "rotation": { "x": 0.10133, "y": 0.2776, "z": 0.32758, "w": 0.89742 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [-0.2, 0.3, -0.2], "Turn": [-1, -0.8, 0.9] } ]
    },
    {
      "uuid": "5af16876-8197-40f1-a8bb-a56278f4f3e8",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating skittle 4",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": -2.3, "y": 0.75, "z": -0.75 }, "rotation": { "x": 0.14038, "y": -0.05124, "z": -0.33905, "w": 0.92882 }, "interpolate": true },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [0.25, 0.25, 0.1], "Turn": [0.5, 1, 0.75] } ]
    },
    {
      "uuid": "69bec58b-2421-406c-9d19-823e2482ef4a",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating domino 5",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.1, "y": 0.8, "z": -0.05 }, "rotation": { "x": 0.06121, "y": 0.23971, "z": 0.23971, "w": 0.93879 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [-0.25, 0.2, -0.1], "Turn": [-0.5, -1, 0.6] } ]
    },
    {
      "uuid": "4a08beab-f258-4d4e-9460-6cdad7c69651",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Floating ball 6",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.75, "y": 0.45, "z": -0.5 }, "rotation": { "x": 0, "y": 0, "z": -0.2474, "w": 0.96891 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "gravity_scale": 0 },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [0.15, 0.35, 0.1], "Turn": [0.5, 0.6, 1.05] } ]
    },
    {
      "uuid": "5e130fcc-84dd-4ea7-b6b2-ac3cffc3e49a",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Fan",
      "Transform3D": { "position": { "x": 0.12, "y": 0, "z": -0.4 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Fan housing.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 0.25, "y": 0.75, "z": 0.6 }, "offset": { "x": -0.02, "y": 0.75, "z": 0 } }
    },
    {
      "uuid": "d7d1eeac-aa19-4fa9-a723-0c11084ad52c",
      "parent": "5e130fcc-84dd-4ea7-b6b2-ac3cffc3e49a",
      "name": "Blades",
      "Transform3D": { "position": { "x": -0.02, "y": 0.85, "z": 0 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Blades.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Blades", "Sound": "d7d1eeac-aa19-4fa9-a723-0c11084ad52c", "Air": "447f844a-0ecc-4b27-b3ba-bd454b1b2174" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Fan.wav}}", "volume_db": -9, "loop": true, "autoplay": true },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "3fd69c3c-1cda-41b0-9529-d8cfd9c467d0",
      "parent": "5e130fcc-84dd-4ea7-b6b2-ac3cffc3e49a",
      "name": "Wind",
      "Transform3D": { "position": { "x": 0.15, "y": 0.5, "z": 0 } },
      "Area3D": {},
      "Collider3D": { "extents": { "x": 1.4, "y": 0.45, "z": 0.72 }, "offset": { "x": 1.4, "y": 0, "z": 0 }, "sensor": true },
      "scripts": [ { "type": "{{Namespace}}.Field", "IsOn": false, "Wind": [12, 0, 0], "Push": 1, "HalfAfter": 1.5 } ],
      "connections": [ { "on": "Field.Switched", "to": "d7d1eeac-aa19-4fa9-a723-0c11084ad52c", "call": "{{Namespace}}.Blades.Turn", "with": { "isOn": { "from": "IsOn" } } } ]
    },
    {
      "uuid": "447f844a-0ecc-4b27-b3ba-bd454b1b2174",
      "parent": "5e130fcc-84dd-4ea7-b6b2-ac3cffc3e49a",
      "name": "Air",
      "Transform3D": { "position": { "x": 0.2, "y": 0.85, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 } },
      "Particles3D": { "emitting": false, "amount": 36, "lifetime": 0.9, "randomness": 0.4, "emission_shape": "sphere", "emission_radius": 0.55, "spread": 0.06, "speed_min": 2.2, "speed_max": 3.6, "gravity": { "x": 0, "y": 0, "z": 0 }, "size": 0.05, "scale_min": 0.5, "scale_end": 0, "color": { "r": 1, "g": 1, "b": 1, "a": 0.55 } }
    },
    {
      "uuid": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Lanes",
      "Transform3D": { "position": { "x": 1.75, "y": 0, "z": -0.4 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lanes.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] }
    },
    {
      "uuid": "774ed455-273b-4111-8c38-12cf2cbd64c4",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Board",
      "Transform3D": { "position": { "x": 0.003, "y": 0.19015, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.03, "z": 0.74 } }
    },
    {
      "uuid": "66c4892a-fe9e-43c6-a8a8-654d98ca0ad2",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Rail 1",
      "Transform3D": { "position": { "x": -0.00349, "y": 0.25483, "z": -0.69 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.065, "z": 0.0225 } }
    },
    {
      "uuid": "b6c7c855-8433-4fb6-8efa-6ac4ea0c3f3c",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Rail 2",
      "Transform3D": { "position": { "x": -0.00349, "y": 0.25483, "z": -0.23 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.065, "z": 0.0225 } }
    },
    {
      "uuid": "e9cca072-8aae-4c18-b739-64353a704c8b",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Rail 3",
      "Transform3D": { "position": { "x": -0.00349, "y": 0.25483, "z": 0.23 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.065, "z": 0.0225 } }
    },
    {
      "uuid": "efe0eadd-81ab-40cf-bdc2-d6316c96079c",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Rail 4",
      "Transform3D": { "position": { "x": -0.00349, "y": 0.25483, "z": 0.69 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.065, "z": 0.0225 } }
    },
    {
      "uuid": "14b893b0-d060-43e0-87e2-b6bb3476ab91",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Lower end",
      "Transform3D": { "position": { "x": -1.297, "y": 0.12504, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.065, "z": 0.71 } }
    },
    {
      "uuid": "c03e5724-36dc-4452-b75c-aa8b6a664624",
      "parent": "1b14e38c-7a8c-4279-a58e-c26811837f85",
      "name": "Upper end",
      "Transform3D": { "position": { "x": 1.28153, "y": 0.46918, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0.04998, "w": 0.99875 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.15, "z": 0.71 } }
    },
    {
      "uuid": "89fc216c-842d-4f64-b6a4-0eb529f7715c",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Light ball",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.6247, "y": 0.2679, "z": -0.86 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/White.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.7, "bounce": 0.2, "density": 12 }
    },
    {
      "uuid": "cb220075-b8e6-4d37-84dc-a57705701fc5",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Wooden ball",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.6247, "y": 0.2679, "z": -0.4 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.7, "bounce": 0.2, "density": 400 },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -8 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "feb5ac29-3062-4891-89ff-e64c9cafae96",
      "parent": "04f5caff-167c-4997-af1f-9c2fe5f36b3f",
      "name": "Iron ball",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.6247, "y": 0.2679, "z": 0.06 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Iron.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.7, "bounce": 0.2, "density": 3500 },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Iron.wav}}", "volume_db": -8 },
      "AudioSpatial3D": { "unit_size": 6 }
    }
  ]
}
