{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Rays",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Rays", "About": "The eye on the left measures how far it sees. The beam on the right opens the gate as soon as something cuts it.", "Source": "Both are a RayCast3D and Game/Beam.cs. That the gate opens is a connection: choose Laser in scenes/stands/rays.json and look at Cut.", "Distance": 7, "Middle": 0.12 },
        { "type": "{{Namespace}}.Experiment", "Does": "Let a ball through the beam" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "3e2126d7-2958-4e7e-87c8-525e8adffa1e", "call": "{{Namespace}}.LetsGo.LetGo" },
        { "on": "Experiment.GoesBack", "to": "f8c6e058-e07d-45d8-906e-b0d8f10046d2", "call": "{{Namespace}}.Slides.Close" },
        { "on": "Experiment.WasSetUp", "to": "f8c6e058-e07d-45d8-906e-b0d8f10046d2", "call": "{{Namespace}}.Slides.Shut" }
      ]
    },
    {
      "uuid": "23a4aadd-2656-4ea6-9f84-ad7914d9f340",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "7d9afa4a-3d81-4e72-a6b9-7f31c5e5035d",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Name",
      "Transform3D": { "position": { "x": -1.35, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Rays.png}}", "size": { "x": 1.57436, "y": 1.57436, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "03e0f841-33bf-44dd-ad97-ba07ba881b8e",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Eye post",
      "Transform3D": { "position": { "x": -2.5, "y": 0, "z": 0.5 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Post.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.06, "height": 0.62, "offset": { "x": 0, "y": 0.31, "z": 0 } }
    },
    {
      "uuid": "0392366e-527d-48f9-830c-ae7557317689",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Eye",
      "Transform3D": { "position": { "x": -2.5, "y": 0.72, "z": 0.5 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Eye.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Sways", "Angle": 0.62, "Seconds": 9 } ]
    },
    {
      "uuid": "3a2a0df1-02e0-420d-b0fe-23d408c7707b",
      "parent": "0392366e-527d-48f9-830c-ae7557317689",
      "name": "Ray",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.2 } },
      "RayCast3D": { "target": { "x": 0, "y": 0, "z": -2.35 } },
      "scripts": [ { "type": "{{Namespace}}.Beam", "Rod": "62291465-36c6-4ff3-a373-d37177803fad", "Dot": "e597a2b4-a1e0-4313-8fb9-0d1f21a55ba9", "Distance": "19040744-5c39-474c-9360-1a5e76a5457a" } ]
    },
    {
      "uuid": "62291465-36c6-4ff3-a373-d37177803fad",
      "parent": "3a2a0df1-02e0-420d-b0fe-23d408c7707b",
      "name": "Rod",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rod.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Laser.mat3d}}" }
    },
    {
      "uuid": "e597a2b4-a1e0-4313-8fb9-0d1f21a55ba9",
      "parent": "3a2a0df1-02e0-420d-b0fe-23d408c7707b",
      "name": "Dot",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -2.35 }, "scale": { "x": 0.28, "y": 0.28, "z": 0.28 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Laser.mat3d}}" }
    },
    {
      "uuid": "19040744-5c39-474c-9360-1a5e76a5457a",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Distance",
      "Transform3D": { "position": { "x": -2.5, "y": 1.18, "z": 0.5 } },
      "Label3D": { "size": 48, "pixel_size": 0.0052, "billboard": "enabled", "color": { "r": 1.35, "g": 1.35, "b": 1.3, "a": 1 }, "text": "0.00 m" }
    },
    {
      "uuid": "f33fa58b-ba8f-480b-9e19-07b1acc7f37f",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 1",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.95, "y": 0.198, "z": -0.75 }, "rotation": { "x": 0, "y": 0.14944, "z": 0, "w": 0.98877 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "689622aa-0969-4097-b233-710ac8c8376a",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 2",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.95, "y": 0.596, "z": -0.75 }, "rotation": { "x": 0, "y": 0.2474, "z": 0, "w": 0.96891 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "b7f3046b-ff71-480d-bc3d-6008a7e06894",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 3",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.65, "y": 0.198, "z": 0.42 }, "rotation": { "x": 0, "y": -0.04998, "z": 0, "w": 0.99875 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "acbc33fd-deb2-4c43-b1ee-62cca5571f4a",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 4",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.65, "y": 0.596, "z": 0.42 }, "rotation": { "x": 0, "y": 0.04998, "z": 0, "w": 0.99875 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "e9c5d4d2-5b86-4f40-ac5e-aed83a6395fc",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 5",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -1.2, "y": 0.198, "z": 1.45 }, "rotation": { "x": 0, "y": 0.2474, "z": 0, "w": 0.96891 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "48fc7a9c-c1f9-4046-a0c3-45d97b1f7dbf",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Cube 6",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -1.2, "y": 0.596, "z": 1.45 }, "rotation": { "x": 0, "y": 0.3429, "z": 0, "w": 0.93937 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Chute",
      "Transform3D": { "position": { "x": 1.55, "y": 0, "z": -0.5 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Chute.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] }
    },
    {
      "uuid": "3c140efb-b5bc-4705-a8c2-df50604909b5",
      "parent": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "name": "Board",
      "Transform3D": { "position": { "x": 0, "y": 0.4808, "z": -0.00795 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 } },
      "Collider3D": { "extents": { "x": 1.2, "y": 0.04, "z": 1.85 }, "friction": 1 }
    },
    {
      "uuid": "b3a38104-8fa4-4516-9077-58c0edaf3b82",
      "parent": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "name": "Left rail",
      "Transform3D": { "position": { "x": -1.2, "y": 0.5788, "z": 0.01192 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.13, "z": 1.85 }, "friction": 1 }
    },
    {
      "uuid": "1792ecbc-9f0f-4ea6-9f04-34ad26c0fb23",
      "parent": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "name": "Middle rail",
      "Transform3D": { "position": { "x": -0.46, "y": 0.5788, "z": 0.01192 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.13, "z": 1.85 }, "friction": 1 }
    },
    {
      "uuid": "3a227e11-5c3b-42a8-be6b-5193075a9aac",
      "parent": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "name": "Right rail",
      "Transform3D": { "position": { "x": 1.2, "y": 0.5788, "z": 0.01192 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.13, "z": 1.85 }, "friction": 1 }
    },
    {
      "uuid": "8e8d1133-9a82-49bd-be32-15f276c59189",
      "parent": "f0d3fffe-a0ba-43c6-bce3-a653927b5131",
      "name": "Upper end",
      "Transform3D": { "position": { "x": 0, "y": 1.01495, "z": -1.7873 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 } },
      "Collider3D": { "extents": { "x": 1.235, "y": 0.21, "z": 0.035 }, "friction": 1 }
    },
    {
      "uuid": "f8c6e058-e07d-45d8-906e-b0d8f10046d2",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Gate",
      "Transform3D": { "position": { "x": 1.92, "y": 0.79588, "z": -1.00526 }, "rotation": { "x": 0.09983, "y": 0, "z": 0, "w": 0.995 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Gate.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 0.73, "y": 0.18, "z": 0.03 } },
      "scripts": [ { "type": "{{Namespace}}.Slides", "Way": [0, 0.62, 0], "Takes": 0.3 } ],
      "connections": [ { "on": "Slides.Opened", "call": "AudioPlayer.Play" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Latch.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "56a0e6ca-b9c1-4133-99d5-30b7b7bb8cd0",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 1",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.28535, "y": 0.82589, "z": -1.19355 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "cf17ff0e-9fbd-463a-aa46-f4964bf14b24",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 2",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.70845, "y": 0.82589, "z": -1.19355 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "ddeac279-2e71-43c4-98c5-7070df7dbd70",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 3",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 2.13155, "y": 0.82589, "z": -1.19355 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "8843caec-68f1-467b-a5cb-556097b9f96c",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 4",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 2.55465, "y": 0.82589, "z": -1.19355 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "173ac364-a4b7-42c0-b5a1-e367b9c2855a",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 5",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.4969, "y": 0.87363, "z": -1.42906 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "9eb5b531-a0e8-4543-9ad9-9643dc1092bb",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 6",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.92, "y": 0.87363, "z": -1.42906 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "494a85d1-0438-43b0-8302-1cc9e851c957",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Ball 7",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 2.3431, "y": 0.87363, "z": -1.42906 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6, "can_sleep": false }
    },
    {
      "uuid": "3e2126d7-2958-4e7e-87c8-525e8adffa1e",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "First ball",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.72, "y": 0.99958, "z": -2.03533 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 0.6 },
      "scripts": [ { "type": "{{Namespace}}.LetsGo" } ]
    },
    {
      "uuid": "cddf9c2f-a35a-40bd-a0bf-a3a07f4b33b0",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Laser",
      "Transform3D": { "position": { "x": 0.19, "y": 0.64, "z": 0.03904 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "RayCast3D": { "target": { "x": 0, "y": 0, "z": -2.72 } },
      "scripts": [ { "type": "{{Namespace}}.Beam", "Rod": "7e2cbbaf-b8b8-40a5-bd1c-18afa2b29a5e" } ],
      "connections": [ { "on": "Beam.Cut", "to": "f8c6e058-e07d-45d8-906e-b0d8f10046d2", "call": "{{Namespace}}.Slides.Open" } ]
    },
    {
      "uuid": "7e2cbbaf-b8b8-40a5-bd1c-18afa2b29a5e",
      "parent": "cddf9c2f-a35a-40bd-a0bf-a3a07f4b33b0",
      "name": "Rod",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rod.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Laser.mat3d}}" }
    },
    {
      "uuid": "aa2f4170-4888-4bd7-9de1-fd575409c0dd",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Laser post",
      "Transform3D": { "position": { "x": 0.11, "y": 0, "z": 0.03904 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Laser post.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "46fa5b92-31c8-42ec-8bc4-18c903cd331b",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Laser's other post",
      "Transform3D": { "position": { "x": 2.99, "y": 0, "z": 0.03904 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Laser post.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "0116cf82-e0e7-4417-8a32-e0d1128b57ff",
      "parent": "a5b69cf4-d868-4e85-bfdc-ca45f1e82f3c",
      "name": "Trough",
      "Transform3D": { "position": { "x": 1.55, "y": 0, "z": 1.62 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Trough.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 1.25, "y": 0.03, "z": 0.375 }, "offset": { "x": 0, "y": 0.03, "z": 0 } }
    },
    {
      "uuid": "6201e072-3939-4127-b890-a94be6729227",
      "parent": "0116cf82-e0e7-4417-8a32-e0d1128b57ff",
      "name": "Behind",
      "Transform3D": { "position": { "x": 0, "y": 0.06, "z": -0.375 } },
      "Collider3D": { "extents": { "x": 1.28, "y": 0.06, "z": 0.035 } }
    },
    {
      "uuid": "c037ff9d-5987-4912-bfff-0ee025c57dd0",
      "parent": "0116cf82-e0e7-4417-8a32-e0d1128b57ff",
      "name": "On the left",
      "Transform3D": { "position": { "x": -1.25, "y": 0.15, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.15, "z": 0.375 } }
    },
    {
      "uuid": "e9ad3fd2-4b65-4cd0-ad6f-99db18d4af7d",
      "parent": "0116cf82-e0e7-4417-8a32-e0d1128b57ff",
      "name": "In front",
      "Transform3D": { "position": { "x": 0, "y": 0.15, "z": 0.375 } },
      "Collider3D": { "extents": { "x": 1.28, "y": 0.15, "z": 0.035 } }
    },
    {
      "uuid": "98bac5e8-0561-4744-ac5d-f66d0401123a",
      "parent": "0116cf82-e0e7-4417-8a32-e0d1128b57ff",
      "name": "On the right",
      "Transform3D": { "position": { "x": 1.25, "y": 0.15, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.15, "z": 0.375 } }
    }
  ]
}
