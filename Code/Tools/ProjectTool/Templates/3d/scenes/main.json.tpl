{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "e92b7c14-0d5a-4a68-b3f1-7c4e8d06a9f2",
      "name": "Game",
      "scripts": [
        { "type": "{{Namespace}}.Controls", "Text": {{ControlsLiteral}} },
        { "type": "{{Namespace}}.Quit" }
      ]
    },
    {
      "uuid": "c2eddd48-0b7a-4f1c-b2a2-d6267c328032",
      "name": "Sky",
      "Environment": { "ambient_intensity": 3500, "tonemap": "neutral" },
      "World3D": { "background": { "x": 0.52, "y": 0.81, "z": 0.94, "w": 1 } }
    },
    {
      "uuid": "a1687310-b8cf-4395-a587-2cfb8a4f31e1",
      "name": "Sun",
      "DirectionalLight3D": { "illuminance": 32000 },
      "Shadow3D": { "cascades": 2, "max_distance": 25 },
      "Transform3D": { "position": { "x": -4, "y": 7, "z": 5 }, "rotation": { "x": -0.38041884, "y": -0.3029164, "z": -0.13344371, "w": 0.86354846 } }
    },
    {
      "uuid": "2d279ebb-15eb-41ab-afad-7ca2e0203c03",
      "name": "Camera",
      "scripts": [ { "type": "{{Namespace}}.MillCamera", "Around": "a2d74142-0ff9-4bb6-a37c-906b490696d4" } ],
      "Camera3D": { "projection": "orthographic", "size": 7, "far": 30, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 13, "local": false },
      "Transform3D": { "position": { "x": 4.7942553, "y": 5.35, "z": 8.7758255 }, "rotation": { "x": -0.20333143, "y": 0.2418949, "z": 0.05191904, "w": 0.94733715 } }
    },
    {
      "uuid": "a2d74142-0ff9-4bb6-a37c-906b490696d4",
      "name": "Ground",
      "Transform3D": {}
    },
    {
      "uuid": "ebd20093-60a7-4c62-9089-b2694a95533d",
      "parent": "a2d74142-0ff9-4bb6-a37c-906b490696d4",
      "name": "Earth",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": -0.55, "z": 0 }, "scale": { "x": 6.6, "y": 0.5, "z": 4.8 } }
    },
    {
      "uuid": "ef07d02e-f262-4180-a675-d91e072abf54",
      "parent": "a2d74142-0ff9-4bb6-a37c-906b490696d4",
      "name": "Left bank",
      "Material3D": { "material": "{{Asset:Assets/Grass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -1.1, "y": -0.15, "z": 0 }, "scale": { "x": 4.4, "y": 0.3, "z": 4.8 } }
    },
    {
      "uuid": "c749ea12-2f5d-4086-b23f-faf9314a9b4f",
      "parent": "a2d74142-0ff9-4bb6-a37c-906b490696d4",
      "name": "Right bank",
      "Material3D": { "material": "{{Asset:Assets/Grass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 2.75, "y": -0.15, "z": 0 }, "scale": { "x": 1.1, "y": 0.3, "z": 4.8 } }
    },
    {
      "uuid": "f3a9222f-fe9c-491b-8bdd-aefb256dbbaa",
      "parent": "a2d74142-0ff9-4bb6-a37c-906b490696d4",
      "name": "Stream",
      "Material3D": { "material": "{{Asset:Assets/River.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 1.65, "y": -0.2, "z": 0 }, "scale": { "x": 1.1, "y": 0.2, "z": 4.8 } }
    },
    {
      "uuid": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Bridge",
      "Transform3D": {}
    },
    {
      "uuid": "1e1da100-d09f-4a85-be65-484dd6a64696",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 1",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.9, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "8eba5b69-d5f4-4abc-b6f9-7debf2b126d1",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 2",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 1.15, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "510ab7bf-a417-4f42-9ad8-fd1491d982fa",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 3",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 1.4, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "e1290c5d-fc6f-41d6-9899-aebc1b2dd2fc",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 4",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 1.65, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "9ca6007c-8545-4c43-90d9-429a5e7821bb",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 5",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 1.9, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "58052512-369a-4eed-85d2-9ea72a590b2c",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 6",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 2.15, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "45ccdad0-b44d-4d86-af6b-03f98cb258b2",
      "parent": "5ec3c375-9276-468f-a976-0d1bfb01ea8e",
      "name": "Plank 7",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 2.4, "y": 0.06, "z": 1 }, "scale": { "x": 0.22, "y": 0.12, "z": 0.9 } }
    },
    {
      "uuid": "0a81d284-ffe6-4a58-a68d-2212f29596ec",
      "name": "Path",
      "Transform3D": {}
    },
    {
      "uuid": "da1157c2-c6b8-40be-bc22-625760ce79f2",
      "parent": "0a81d284-ffe6-4a58-a68d-2212f29596ec",
      "name": "Stone 1",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.6, "y": 0.025, "z": 0.56 }, "scale": { "x": 0.78, "y": 0.05, "z": 0.37 } }
    },
    {
      "uuid": "99410764-e1f4-4727-a84a-634db343a2c5",
      "parent": "0a81d284-ffe6-4a58-a68d-2212f29596ec",
      "name": "Stone 2",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.6, "y": 0.025, "z": 1.06 }, "scale": { "x": 0.78, "y": 0.05, "z": 0.37 } }
    },
    {
      "uuid": "264aad3b-0767-4b18-8492-f46d0e67fa55",
      "parent": "0a81d284-ffe6-4a58-a68d-2212f29596ec",
      "name": "Stone 3",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.6, "y": 0.025, "z": 1.56 }, "scale": { "x": 0.78, "y": 0.05, "z": 0.37 } }
    },
    {
      "uuid": "68923eb9-49de-4c8e-98e8-48c5e5125127",
      "parent": "0a81d284-ffe6-4a58-a68d-2212f29596ec",
      "name": "Stone 4",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.6, "y": 0.025, "z": 2.06 }, "scale": { "x": 0.78, "y": 0.05, "z": 0.37 } }
    },
    {
      "uuid": "173f3d39-3633-41b1-b262-215bc60648a8",
      "name": "Tall pine",
      "Transform3D": { "position": { "x": -2.6, "y": 0, "z": -1.6 } }
    },
    {
      "uuid": "7d75e6c8-0ec8-4265-ba65-e511e57c6d03",
      "parent": "173f3d39-3633-41b1-b262-215bc60648a8",
      "name": "Trunk",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.525, "z": 0 }, "scale": { "x": 0.18, "y": 1.05, "z": 0.18 } }
    },
    {
      "uuid": "15a95e70-d581-43af-bfe1-6d178a9db357",
      "parent": "173f3d39-3633-41b1-b262-215bc60648a8",
      "name": "Leaves",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.26, "z": 0 }, "scale": { "x": 0.84, "y": 1.0079999, "z": 0.84 } }
    },
    {
      "uuid": "e8ceff93-7c95-44fd-8b12-4cd4d1ed2863",
      "parent": "173f3d39-3633-41b1-b262-215bc60648a8",
      "name": "Top",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.9319999, "z": 0 }, "scale": { "x": 0.56, "y": 0.588, "z": 0.56 } }
    },
    {
      "uuid": "d9a2dfd8-0060-46a2-8ffa-eb534783f9cb",
      "name": "Small pine",
      "Transform3D": { "position": { "x": -2.55, "y": 0, "z": 0 } }
    },
    {
      "uuid": "45e90752-be37-4000-abe7-e0cbcb857c0f",
      "parent": "d9a2dfd8-0060-46a2-8ffa-eb534783f9cb",
      "name": "Trunk",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.35, "z": 0 }, "scale": { "x": 0.18, "y": 0.7, "z": 0.18 } }
    },
    {
      "uuid": "a99b51e2-db2b-4192-82bd-ef8d17318b14",
      "parent": "d9a2dfd8-0060-46a2-8ffa-eb534783f9cb",
      "name": "Leaves",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.84000003, "z": 0 }, "scale": { "x": 0.84, "y": 0.672, "z": 0.84 } }
    },
    {
      "uuid": "504a70ce-977c-47e1-acf9-5459e316966f",
      "parent": "d9a2dfd8-0060-46a2-8ffa-eb534783f9cb",
      "name": "Top",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.288, "z": 0 }, "scale": { "x": 0.56, "y": 0.392, "z": 0.56 } }
    },
    {
      "uuid": "2ca74014-5078-4240-8ac2-f8d61c6ee825",
      "name": "Pine by the stream",
      "Transform3D": { "position": { "x": 2.7, "y": 0, "z": -1.55 } }
    },
    {
      "uuid": "5bf9bb5e-3bfd-45f0-8356-a249f1e3f980",
      "parent": "2ca74014-5078-4240-8ac2-f8d61c6ee825",
      "name": "Trunk",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.45, "z": 0 }, "scale": { "x": 0.18, "y": 0.9, "z": 0.18 } }
    },
    {
      "uuid": "23a6d7c1-153b-41b7-b73f-72a47e6eb527",
      "parent": "2ca74014-5078-4240-8ac2-f8d61c6ee825",
      "name": "Leaves",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.08, "z": 0 }, "scale": { "x": 0.84, "y": 0.86399996, "z": 0.84 } }
    },
    {
      "uuid": "83844e07-1661-4ee1-af2a-087fc1d6ff3c",
      "parent": "2ca74014-5078-4240-8ac2-f8d61c6ee825",
      "name": "Top",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.656, "z": 0 }, "scale": { "x": 0.56, "y": 0.504, "z": 0.56 } }
    },
    {
      "uuid": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulips by the path",
      "Transform3D": { "position": { "x": -2.7, "y": 0, "z": 1.45 } }
    },
    {
      "uuid": "76276dbf-1a9d-4002-9d9a-c95f61f51d24",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Stem 1",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "e5a7f382-56a3-403c-9b72-feec7f952eb0",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulip 1",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "08779f88-cb6d-4aeb-8734-727a54393eb8",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Stem 2",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.14, "y": 0.11, "z": 0.27 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "ccccddc0-36de-4e58-a04b-952edee15527",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulip 2",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.14, "y": 0.26, "z": 0.27 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "d04f701a-3ab1-4b84-9274-2302aee74f09",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Stem 3",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.28, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "45e75de2-869a-49ae-9ace-898ea3b7cc3b",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulip 3",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.28, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "934bb402-b3d4-4876-b9cf-3a3ae496103b",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Stem 4",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.42000002, "y": 0.11, "z": 0.27 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "0bc8b061-0d0a-4b49-a3cb-a67ea744627a",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulip 4",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.42000002, "y": 0.26, "z": 0.27 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "bfdcde75-ddd9-404b-af11-f7ac56a77bb8",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Stem 5",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.56, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "11bca9ed-f489-424f-9577-14032f477c12",
      "parent": "f4511026-09b5-44af-b8f3-8776ab1afcc6",
      "name": "Tulip 5",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.56, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulips by the stream",
      "Transform3D": { "position": { "x": 0.26, "y": 0, "z": 1.7 } }
    },
    {
      "uuid": "bd6e3ee0-8fc9-4ca6-9fb8-960be65149f6",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Stem 1",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "41ed2d75-6a81-471f-bb5a-96c55c93cd66",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulip 1",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "008fbb6c-df5f-4053-b5a1-37f0c9518fd2",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Stem 2",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.14, "y": 0.11, "z": 0.27 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "5f674104-61a1-4519-b1eb-ac29c29508e4",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulip 2",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.14, "y": 0.26, "z": 0.27 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "1447b651-052b-4987-ad5f-81ad066ac452",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Stem 3",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.28, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "ad2ff960-a0cb-44da-9937-bae1643ba1c3",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulip 3",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.28, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "f554590a-7c42-4c67-81d8-113ee11d7ab7",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Stem 4",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.42000002, "y": 0.11, "z": 0.27 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "290c9522-a6bd-4730-9b5b-42ba5c5d8c2e",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulip 4",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.42000002, "y": 0.26, "z": 0.27 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "85a1c175-39ec-4e3d-8459-c83878ad5935",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Stem 5",
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.56, "y": 0.11, "z": 0 }, "scale": { "x": 0.045, "y": 0.22, "z": 0.045 } }
    },
    {
      "uuid": "cab2b2c9-d82e-41e6-bbda-2919f3dda22a",
      "parent": "f9e723f7-ea35-4292-8e9e-ae799976f6e4",
      "name": "Tulip 5",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.56, "y": 0.26, "z": 0 }, "scale": { "x": 0.14, "y": 0.14, "z": 0.14 } }
    },
    {
      "uuid": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Mill",
      "Transform3D": { "position": { "x": -0.6, "y": 0, "z": -0.6 } }
    },
    {
      "uuid": "1f0e17c3-3866-4f9f-8eff-57722cc4612e",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Walls",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.2, "z": 0 }, "scale": { "x": 1.7, "y": 2.4, "z": 1.8 } }
    },
    {
      "uuid": "a665a749-40e6-4a06-972b-378f66424f33",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Gable",
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": {
        "position": { "x": 0, "y": 2.4, "z": 0 },
        "rotation": { "x": 0, "y": 0, "z": 0.38268346, "w": 0.9238795 },
        "scale": { "x": 1.2, "y": 1.2, "z": 1.79 }
      }
    },
    {
      "uuid": "dade4bb8-2d4d-4193-890d-3e96076d3200",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Door",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0.91 }, "scale": { "x": 0.64, "y": 1, "z": 0.06 } }
    },
    {
      "uuid": "0e66c4cd-5f17-49ff-a6c2-3b496975b9fc",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Door knob",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.2, "y": 0.47, "z": 0.96 }, "scale": { "x": 0.09, "y": 0.09, "z": 0.09 } }
    },
    {
      "uuid": "bc6d2d0a-9bd8-42cc-8042-3faeb69ef0b8",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Left roof",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": {
        "position": { "x": -0.5, "y": 2.8, "z": 0 },
        "rotation": { "x": 0, "y": 0, "z": 0.38268346, "w": 0.9238795 },
        "scale": { "x": 1.54, "y": 0.17, "z": 2.16 }
      }
    },
    {
      "uuid": "5ebe6b12-3048-473e-b5b6-43de5273b60c",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Left window frame",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.86, "y": 1.45, "z": 0 }, "scale": { "x": 0.06, "y": 0.62, "z": 0.52 } }
    },
    {
      "uuid": "2e7bbeb2-c8ec-402c-bca7-ee4995fc48df",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Left window",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.9, "y": 1.45, "z": 0 }, "scale": { "x": 0.04, "y": 0.46, "z": 0.36 } }
    },
    {
      "uuid": "dba9e14e-f9e9-43b0-ac19-c46d5459823f",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Left window bar across",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.92, "y": 1.45, "z": 0 }, "scale": { "x": 0.05, "y": 0.05, "z": 0.52 } }
    },
    {
      "uuid": "a235fa92-0c46-4d5f-b0db-a419d4444c3a",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Left window bar up",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": -0.91, "y": 1.45, "z": 0 }, "scale": { "x": 0.05, "y": 0.62, "z": 0.05 } }
    },
    {
      "uuid": "9f4037a2-098f-4c28-b5c8-1db7e3f25f67",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Right roof",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": {
        "position": { "x": 0.5, "y": 2.8, "z": 0 },
        "rotation": { "x": -0, "y": -0, "z": -0.38268346, "w": 0.9238795 },
        "scale": { "x": 1.54, "y": 0.17, "z": 2.16 }
      }
    },
    {
      "uuid": "da75d577-3491-4231-b6e5-3b6cf378fe0f",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Right window frame",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.86, "y": 1.45, "z": 0 }, "scale": { "x": 0.06, "y": 0.62, "z": 0.52 } }
    },
    {
      "uuid": "8eb4780b-2f45-4f1d-865c-8d9ab4eead7c",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Right window",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.9, "y": 1.45, "z": 0 }, "scale": { "x": 0.04, "y": 0.46, "z": 0.36 } }
    },
    {
      "uuid": "dc3fdf94-8a72-43bc-9757-86820ce02c16",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Right window bar across",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.92, "y": 1.45, "z": 0 }, "scale": { "x": 0.05, "y": 0.05, "z": 0.52 } }
    },
    {
      "uuid": "87c9577b-378f-496a-a14c-76f6f755a440",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Right window bar up",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.91, "y": 1.45, "z": 0 }, "scale": { "x": 0.05, "y": 0.62, "z": 0.05 } }
    },
    {
      "uuid": "36dd2ec8-5df9-47fd-85e7-55c86e57eb27",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Axle",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 2.38, "z": 1.06 }, "scale": { "x": 0.19, "y": 0.19, "z": 0.45 } }
    },
    {
      "uuid": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "parent": "8229e73e-f2b8-4029-8ad8-f7974e504df1",
      "name": "Sails",
      "scripts": [ { "type": "{{Namespace}}.Sails" } ],
      "Transform3D": { "position": { "x": 0, "y": 2.38, "z": 1.29 }, "rotation": { "x": 0, "y": 0, "z": 0.38268346, "w": 0.9238795 } }
    },
    {
      "uuid": "dc31782e-3337-4c94-bae5-c9a7a83f5436",
      "parent": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "name": "Hub",
      "Material3D": { "material": "{{Asset:Assets/Brick.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.08 }, "scale": { "x": 0.34, "y": 0.34, "z": 0.34 } }
    },
    {
      "uuid": "f0147019-84d2-4856-acc7-be020bd5464a",
      "parent": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "name": "Sail 1",
      "Transform3D": {}
    },
    {
      "uuid": "10073be1-273e-4245-ad6d-b1105abbe9ec",
      "parent": "f0147019-84d2-4856-acc7-be020bd5464a",
      "name": "Pole",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.88, "z": 0 }, "scale": { "x": 0.1, "y": 1.76, "z": 0.1 } }
    },
    {
      "uuid": "8e86b490-733c-4ed9-8435-eeffedaeb476",
      "parent": "f0147019-84d2-4856-acc7-be020bd5464a",
      "name": "Cloth",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.22, "y": 1.21, "z": 0 }, "scale": { "x": 0.34, "y": 1.1, "z": 0.07 } }
    },
    {
      "uuid": "f694d604-ed75-4178-8fda-1b1a2cf2ad72",
      "parent": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "name": "Sail 2",
      "Transform3D": { "rotation": { "x": 0, "y": 0, "z": 0.70710677, "w": 0.70710677 } }
    },
    {
      "uuid": "e5a8a83b-adbe-405a-85f8-06f886649fcb",
      "parent": "f694d604-ed75-4178-8fda-1b1a2cf2ad72",
      "name": "Pole",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.88, "z": 0 }, "scale": { "x": 0.1, "y": 1.76, "z": 0.1 } }
    },
    {
      "uuid": "c8913b3a-0b51-4279-b249-e4735cd16be9",
      "parent": "f694d604-ed75-4178-8fda-1b1a2cf2ad72",
      "name": "Cloth",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.22, "y": 1.21, "z": 0 }, "scale": { "x": 0.34, "y": 1.1, "z": 0.07 } }
    },
    {
      "uuid": "78b03576-eb27-4d7e-95ff-d19a509c1fe5",
      "parent": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "name": "Sail 3",
      "Transform3D": { "rotation": { "x": 0, "y": 0, "z": 1, "w": -4.371139E-08 } }
    },
    {
      "uuid": "d258c11b-1f99-48bb-82ec-f0cd3284d700",
      "parent": "78b03576-eb27-4d7e-95ff-d19a509c1fe5",
      "name": "Pole",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.88, "z": 0 }, "scale": { "x": 0.1, "y": 1.76, "z": 0.1 } }
    },
    {
      "uuid": "ebfc4691-c98e-4ea2-82a6-9241b060390c",
      "parent": "78b03576-eb27-4d7e-95ff-d19a509c1fe5",
      "name": "Cloth",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.22, "y": 1.21, "z": 0 }, "scale": { "x": 0.34, "y": 1.1, "z": 0.07 } }
    },
    {
      "uuid": "fbb4ef89-0078-462d-9550-e4a8f6e9dbaf",
      "parent": "f7f5c073-cff1-4baf-ad90-fab361b9dc1b",
      "name": "Sail 4",
      "Transform3D": { "rotation": { "x": 0, "y": 0, "z": 0.70710677, "w": -0.70710677 } }
    },
    {
      "uuid": "5bffa857-a95d-4357-80c1-83c77f2d6f53",
      "parent": "fbb4ef89-0078-462d-9550-e4a8f6e9dbaf",
      "name": "Pole",
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0, "y": 0.88, "z": 0 }, "scale": { "x": 0.1, "y": 1.76, "z": 0.1 } }
    },
    {
      "uuid": "3773c499-71ab-449f-b235-a4c4d8b73661",
      "parent": "fbb4ef89-0078-462d-9550-e4a8f6e9dbaf",
      "name": "Cloth",
      "Material3D": { "material": "{{Asset:Assets/Gold.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": {},
      "Transform3D": { "position": { "x": 0.22, "y": 1.21, "z": 0 }, "scale": { "x": 0.34, "y": 1.1, "z": 0.07 } }
    }
  ]
}
