{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "af1c33ae-d6da-4b02-96db-d68b5faf31f9",
      "name": "World",
      "Sky3D": { "altitude": 200, "haze_density": 0.7, "cloud_bottom": 2400, "cloud_top": 3500, "cloud_scale": 2600, "cloud_coverage": 0.36, "cloud_density": 0.4, "cloud_distance": 45000, "cloud_wind_speed": 14, "cloud_shadows": 0 },
      "Environment": { "ambient_intensity": 9000, "tonemap": "neutral", "glow": true, "glow_intensity": 0.05, "glow_spread": 0.65 },
      "GlobalIllumination3D": { "screen_radius": 0.8 }
    },
    {
      "uuid": "b2f6ffb0-572e-4fc0-9fa6-561504a111dc",
      "name": "Sun",
      "Transform3D": { "rotation": { "x": -0.37086, "y": 0.28098, "z": 0.1188, "w": 0.87716 } },
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.975, "b": 0.935, "a": 1 }, "illuminance": 105000, "body": "sun" },
      "Shadow3D": { "max_distance": 70, "blur": 1.8 }
    },
    {
      "uuid": "50011270-6e71-41e8-a11f-46c552a189e4",
      "name": "Camera",
      "Transform3D": { "position": { "x": 0, "y": 15.6, "z": 16.2 }, "rotation": { "x": -0.31514, "y": 0, "z": 0, "w": 0.94905 } },
      "Camera3D": { "field_of_view": 0.82, "far": 20000, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 13.5 },
      "AudioListener3D": {},
      "scripts": [ { "type": "{{Namespace}}.TourCamera", "Stands": "f36d455a-5730-4f58-9158-2e73bf6838ad", "First": "a1015f08-f12b-46f1-a1d8-6d190c3b1d01", "Title": "bf2923df-3066-4a4b-b7b9-e582eaf56199", "About": "6b47a8fd-f103-4593-a84e-cf10c26dc387", "Source": "9aa8359c-67c5-4fbf-b4a2-6d37e7cbd5e3", "Overview": "Physics Playground", "Distance": 7, "Nearest": 0.4, "Middle": 0.6, "Climb": 0.42, "Quickness": 5 } ]
    },
    {
      "uuid": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Stands",
      "Transform3D": {}
    },
    {
      "uuid": "a1015f08-f12b-46f1-a1d8-6d190c3b1d01",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Dominoes",
      "instance": "{{Asset:scenes/stands/dominoes.json}}",
      "Transform3D": { "position": { "x": -10.5, "y": 0, "z": 0 } }
    },
    {
      "uuid": "d476e4c8-5347-425e-b3c0-ac6a0b6c5524",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Cart",
      "instance": "{{Asset:scenes/stands/cart.json}}",
      "Transform3D": { "position": { "x": -3.5, "y": 0, "z": 0 } }
    },
    {
      "uuid": "27b41444-9e49-4bac-9beb-62b736e02326",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Pusher",
      "instance": "{{Asset:scenes/stands/pusher.json}}",
      "Transform3D": { "position": { "x": 3.5, "y": 0, "z": 0 } }
    },
    {
      "uuid": "ae3c984d-1668-437c-897c-89f1343d4cea",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Fast balls",
      "instance": "{{Asset:scenes/stands/fast-balls.json}}",
      "Transform3D": { "position": { "x": 10.5, "y": 0, "z": 0 } }
    },
    {
      "uuid": "50cbcfe2-ac1b-4876-8add-4c73aaf57309",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Hinges",
      "instance": "{{Asset:scenes/stands/hinges.json}}",
      "Transform3D": { "position": { "x": -10.5, "y": 0, "z": -6.2 } }
    },
    {
      "uuid": "7d2070d6-a9de-4262-b536-6312d3c20422",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Rays",
      "instance": "{{Asset:scenes/stands/rays.json}}",
      "Transform3D": { "position": { "x": -3.5, "y": 0, "z": -6.2 } }
    },
    {
      "uuid": "05b1a0a5-54b0-4345-ad1c-fdcc0bee4d25",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Spring",
      "instance": "{{Asset:scenes/stands/spring.json}}",
      "Transform3D": { "position": { "x": 3.5, "y": 0, "z": -6.2 } }
    },
    {
      "uuid": "82fb08c5-01cf-4640-958b-625540dd460a",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Bounce and grip",
      "instance": "{{Asset:scenes/stands/bounce-and-grip.json}}",
      "Transform3D": { "position": { "x": 10.5, "y": 0, "z": -6.2 } }
    },
    {
      "uuid": "0626e610-7ab6-4f45-965f-ea0b7a4c0cc8",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Chain",
      "instance": "{{Asset:scenes/stands/chain.json}}",
      "Transform3D": { "position": { "x": -10.5, "y": 0, "z": -12.4 } }
    },
    {
      "uuid": "1cd395dd-3ae2-41f4-9d30-0ea2b70b9344",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Tower",
      "instance": "{{Asset:scenes/stands/tower.json}}",
      "Transform3D": { "position": { "x": -3.5, "y": 0, "z": -12.4 } }
    },
    {
      "uuid": "be2505ce-8640-4d9a-96e3-62ab2756858f",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Doll",
      "instance": "{{Asset:scenes/stands/doll.json}}",
      "Transform3D": { "position": { "x": 3.5, "y": 0, "z": -12.4 } }
    },
    {
      "uuid": "e18a658b-1e13-4f18-9f1c-9dbacdc24921",
      "parent": "f36d455a-5730-4f58-9158-2e73bf6838ad",
      "name": "Fields",
      "instance": "{{Asset:scenes/stands/fields.json}}",
      "Transform3D": { "position": { "x": 10.5, "y": 0, "z": -12.4 } }
    },
    {
      "uuid": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Balls",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Experiment", "Does": "" },
        { "type": "{{Namespace}}.Thrower", "Eye": "50011270-6e71-41e8-a11f-46c552a189e4", "Mark": "97ffee4b-d32d-4ccc-b85f-83bac70cb5c7", "Sound": "8daaf6fa-0519-4d0e-8935-d620b75ae9b6" }
      ]
    },
    {
      "uuid": "13acf3e1-a3ee-4b30-af7a-544260c02f99",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 1",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.665, "y": 0.62, "z": 3.32 }, "rotation": { "x": 0, "y": 0, "z": 0.14944, "w": 0.98877 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "89c3dd3d-6a33-484b-ae96-db11d19f412b",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 2",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.295, "y": 0.62, "z": 3.32 }, "rotation": { "x": 0.17435, "y": 0.09525, "z": 0.46987, "w": 0.86009 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "5d5872bd-f8a8-4fc7-8b4d-d0131cc6742b",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 3",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -0.925, "y": 0.62, "z": 3.32 }, "rotation": { "x": 0.25701, "y": 0.29256, "z": 0.69198, "w": 0.60788 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "4a69fdd8-3f3d-424b-ac0a-5c2a7f218493",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 4",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -0.555, "y": 0.62, "z": 3.32 }, "rotation": { "x": 0.2046, "y": 0.52627, "z": 0.76925, "w": 0.29907 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "a2b0ae36-a1e8-4eca-9448-067328d1e49b",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 5",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -0.185, "y": 0.62, "z": 3.32 }, "rotation": { "x": 0.01492, "y": 0.7172, "z": 0.69656, "w": 0.01449 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "8905ddd1-4864-4db5-9e82-44715c70dcd8",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 6",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.185, "y": 0.62, "z": 3.32 }, "rotation": { "x": -0.27204, "y": 0.79628, "z": 0.51129, "w": -0.17467 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "724027a8-a1fc-4a08-987d-afcdf84440f6",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 7",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.555, "y": 0.62, "z": 3.32 }, "rotation": { "x": -0.58548, "y": 0.72519, "z": 0.28194, "w": -0.22762 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "64d53c0a-56f4-4886-ad35-c497173871ca",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 8",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 0.925, "y": 0.62, "z": 3.32 }, "rotation": { "x": -0.84442, "y": 0.508, "z": 0.08762, "w": -0.14564 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "08f1f9be-b51e-4688-a37c-58f5f9b3dbbe",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 9",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.295, "y": 0.62, "z": 3.32 }, "rotation": { "x": -0.98128, "y": 0.19034, "z": -0.00556, "w": 0.02867 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "667bee5e-af34-412a-a896-bdcdeb0338c4",
      "parent": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26",
      "name": "Ball 10",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": 1.665, "y": 0.62, "z": 3.32 }, "rotation": { "x": -0.96165, "y": -0.15362, "z": 0.03584, "w": 0.22436 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 0.6 }
    },
    {
      "uuid": "8daaf6fa-0519-4d0e-8935-d620b75ae9b6",
      "name": "Throwing",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Throw.wav}}", "volume_db": -9 }
    },
    {
      "uuid": "03014b32-8a67-437a-94be-b46303834efe",
      "name": "Set up",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Set up.wav}}", "volume_db": -10 }
    },
    {
      "uuid": "97ffee4b-d32d-4ccc-b85f-83bac70cb5c7",
      "name": "Mark",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Ring.png}}", "size": { "x": 0.3, "y": 0.3, "z": 0.3 }, "angle_fade": 0 },
      "scripts": [ { "type": "{{Namespace}}.Aim" } ]
    },
    {
      "uuid": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Yard",
      "Transform3D": {}
    },
    {
      "uuid": "6c29f56f-6c0f-4b43-83ce-318b9c9a4d73",
      "parent": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Court",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -6.2 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Court.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Kerb", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Court", "material": "{{Asset:Assets/Materials/Court.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 14.8, "y": 0.5, "z": 10.3 }, "offset": { "x": 0, "y": -0.5, "z": 0 }, "friction": 1 }
    },
    {
      "uuid": "701a1d66-6de7-44d2-89b7-70946b87a0f3",
      "parent": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Lawn",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -6.2 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lawn.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Grass", "material": "{{Asset:Assets/Materials/Grass.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 60, "y": 0.5, "z": 60 }, "offset": { "x": 0, "y": -0.62, "z": 0 }, "friction": 1 }
    },
    {
      "uuid": "b7df5677-a4ac-40dd-ba18-5e097a331722",
      "parent": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Ball rack",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 3.32 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball rack.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] }
    },
    {
      "uuid": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "parent": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Fences",
      "Transform3D": {}
    },
    {
      "uuid": "1e6fe1e6-9b54-4263-93a5-48421fa6551d",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 1",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -13.65, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "055c80a8-14a2-4422-bda8-7b7f646e3dd6",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 2",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -11.55, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "23afda42-2acb-4481-92d2-d3afbedc64ed",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 3",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -9.45, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "e5c11137-9756-40d5-9c68-15d6d58e5373",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 4",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -7.35, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "ca0e9eea-871d-4f38-a983-2fb88dc21fce",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 5",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -5.25, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "f75d2118-81ae-43d8-8834-d3c29bd59088",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 6",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -3.15, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "19391342-4389-45b5-ad24-570d87bf61c4",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 7",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -1.05, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "2cac950c-d06a-44c5-8d3f-25fa7ce6336a",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 8",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "c06c80bc-9300-4b2d-850a-ec461bc84662",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 9",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 3.15, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "40d7ecef-823e-4276-91c7-d4cd5e82f206",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 10",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 5.25, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "c17e7adb-97df-4bcc-a173-cc06710aab0e",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 11",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 7.35, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "b52b515e-9997-48d3-b2d7-910ddaf38d62",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 12",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 9.45, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "e3d44306-670a-4b41-a844-710a9397bfdc",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 13",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 11.55, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "89e4987d-c8e1-4f73-8903-d80cd5f4faa3",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 14",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 13.65, "y": 0, "z": -16.35 } }
    },
    {
      "uuid": "785148f8-93af-4efc-be42-1bddebabfff5",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 15",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -15.3 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "4b6e02bc-bb5a-4b2d-9827-0e098efd0781",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 16",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -15.3 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "3bb390f6-fa33-47f5-b81d-191a854631b1",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 17",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -13.27 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "32454f75-769e-4b6a-9378-182207099aba",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 18",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -13.27 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "432891c3-0fff-40c8-b0b8-5a483850c49c",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 19",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -11.24 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "25a1db47-f821-4abb-bf58-988a8028ed0b",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 20",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -11.24 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "0fcabb02-c1e9-4e0b-b81e-8b5dbc3e2f67",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 21",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -9.21 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "d0d19d69-bf8a-4ebb-8fab-bef2c949dfbd",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 22",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -9.21 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "b9a32c22-7569-4606-9495-33ca27edb8d4",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 23",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -7.18 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "a1e975bd-1c4d-41c9-8f30-ef8a8a16fda5",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 24",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -7.18 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "5e3af482-689a-4566-b3b7-5ec3d3d22332",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 25",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -5.15 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "376c7a88-01f4-4c4e-a0cc-ae4a03d91f0f",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 26",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -5.15 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "5be9f661-0b01-46f3-a2eb-ad25d2b8c975",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 27",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -3.12 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "c4e8abba-4958-404e-ab7d-ea21d7a784c6",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 28",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -3.12 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "a1f378fe-20ed-4077-8442-d4f24819c848",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 29",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": -1.09 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "f5f75a43-daeb-42ad-909b-3c2741321019",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 30",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": -1.09 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "4de229f0-eb2b-46af-9556-53abb0cbefd3",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 31",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": 0.94 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "8d52f673-9cfb-4c7e-aeb3-a4bc64adb3a6",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 32",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": 0.94 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "0a9ce561-0da4-49c0-ad29-b70c61ff7282",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 33",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -14.65, "y": 0, "z": 2.97 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "165df782-5e7d-45f3-ab46-e572f2c27983",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "Fence 34",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 14.65, "y": 0, "z": 2.97 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "d8ae207d-b449-47c8-95f4-b3f286260734",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "What stops things behind",
      "Transform3D": { "position": { "x": 0, "y": 1.5, "z": -16.35 } },
      "Collider3D": { "extents": { "x": 14.8, "y": 2, "z": 0.05 } }
    },
    {
      "uuid": "cb8ff76f-486d-44bb-b6d3-cdb62533fb42",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "What stops things on the left",
      "Transform3D": { "position": { "x": -14.65, "y": 1.5, "z": -6.2 } },
      "Collider3D": { "extents": { "x": 0.05, "y": 2, "z": 10.3 } }
    },
    {
      "uuid": "64a3eba4-217e-4db4-8475-5dca55138ca0",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "What stops things on the right",
      "Transform3D": { "position": { "x": 14.65, "y": 1.5, "z": -6.2 } },
      "Collider3D": { "extents": { "x": 0.05, "y": 2, "z": 10.3 } }
    },
    {
      "uuid": "0735c316-15e8-48ef-b3ab-70c5560f0190",
      "parent": "c4549fdc-5aa2-4c2f-b364-2745a08d3d4d",
      "name": "What stops things in front",
      "Transform3D": { "position": { "x": 0, "y": 0.1, "z": 3.95 } },
      "Collider3D": { "extents": { "x": 14.8, "y": 0.2, "z": 0.06 } }
    },
    {
      "uuid": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "parent": "d1a0a0fd-9805-4853-9fe6-81e3187c946e",
      "name": "Garden",
      "Transform3D": {}
    },
    {
      "uuid": "45d6d1dc-405b-4bce-983c-0c42a71bfff4",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Rainbow",
      "Transform3D": { "position": { "x": 1.5, "y": 0, "z": -23.5 }, "rotation": { "x": 0, "y": 0.05996, "z": 0, "w": 0.9982 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rainbow.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Light green", "material": "{{Asset:Assets/Materials/Light green.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "02bc74a4-03d5-49f3-bd57-d4029e19396c",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "House 1",
      "instance": "{{Asset:scenes/house.json}}",
      "Transform3D": { "position": { "x": -10.5, "y": -0.1, "z": -21.5 }, "rotation": { "x": 0, "y": 0.17411, "z": 0, "w": 0.98473 }, "scale": { "x": 1.25, "y": 1.25, "z": 1.25 } }
    },
    {
      "uuid": "9a29724a-000d-4e05-8369-bcbd65d0b324",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "House 2",
      "instance": "{{Asset:scenes/house.json}}",
      "Transform3D": { "position": { "x": 13, "y": -0.1, "z": -22.5 }, "rotation": { "x": 0, "y": -0.19867, "z": 0, "w": 0.98007 }, "scale": { "x": 1.4, "y": 1.4, "z": 1.4 } }
    },
    {
      "uuid": "f9ba6a2c-58b4-4de1-8a83-b83d79e3df2b",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "House 3",
      "instance": "{{Asset:scenes/house.json}}",
      "Transform3D": { "position": { "x": 23, "y": -0.1, "z": -8 }, "rotation": { "x": 0, "y": -0.56464, "z": 0, "w": 0.82534 }, "scale": { "x": 1.3, "y": 1.3, "z": 1.3 } }
    },
    {
      "uuid": "5014881f-a792-4547-93fc-ceb6a3b46555",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "House 4",
      "instance": "{{Asset:scenes/house.json}}",
      "Transform3D": { "position": { "x": -23.5, "y": -0.1, "z": -11 }, "rotation": { "x": 0, "y": 0.54383, "z": 0, "w": 0.83919 }, "scale": { "x": 1.35, "y": 1.35, "z": 1.35 } }
    },
    {
      "uuid": "60297274-3402-4472-8a3d-feab2b6684b4",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 1",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": -17.2, "y": -0.1, "z": -3 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "b143e8de-993d-49f6-8b98-e88c1607a610",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 2",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": -17.2, "y": -0.1, "z": -5.8 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "f85dc9cd-4b14-4744-ae6a-1f4836b3feee",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 3",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": 17.2, "y": -0.1, "z": -12 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "640e3fc8-90bf-4131-ab18-5bc356d4f2bc",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 4",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": 17.2, "y": -0.1, "z": -9.2 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "5c8d6a9f-bed6-4d4f-b0d5-70a3ac9c910b",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 5",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": -4.6, "y": -0.1, "z": -18.3 } }
    },
    {
      "uuid": "9f8d92c9-95f1-4ba2-b122-1b13b1e9f2af",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Hedge 6",
      "instance": "{{Asset:scenes/hedge.json}}",
      "Transform3D": { "position": { "x": 7.4, "y": -0.1, "z": -18.3 } }
    },
    {
      "uuid": "ab5896fe-0e14-4620-afde-d437bd0f582d",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 1",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -17.6, "y": -0.12, "z": -9.5 }, "rotation": { "x": 0, "y": 0.91263, "z": 0, "w": 0.4088 }, "scale": { "x": 1.52919, "y": 1.52919, "z": 1.52919 } }
    },
    {
      "uuid": "f9da0848-a3db-4720-ba26-cf02e5b17ffe",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 2",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": -19, "y": -0.12, "z": 1.5 }, "rotation": { "x": 0, "y": 0.91631, "z": 0, "w": -0.40046 }, "scale": { "x": 1.07874, "y": 1.07874, "z": 1.07874 } }
    },
    {
      "uuid": "8a6ee4ee-a78c-4e35-a5d3-09c55baaf738",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 3",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -16.5, "y": -0.12, "z": -19.5 }, "rotation": { "x": 0, "y": 0.89089, "z": 0, "w": 0.45422 }, "scale": { "x": 1.42189, "y": 1.42189, "z": 1.42189 } }
    },
    {
      "uuid": "8af929de-061a-429e-83a4-8412b6277c2a",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 4",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": -6.8, "y": -0.12, "z": -20.6 }, "rotation": { "x": 0, "y": 0.12693, "z": 0, "w": 0.99191 }, "scale": { "x": 1.57468, "y": 1.57468, "z": 1.57468 } }
    },
    {
      "uuid": "730818c1-ae5a-4f61-9650-7e82506da63d",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 5",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -14.5, "y": -0.12, "z": -25 }, "rotation": { "x": 0, "y": 0.5736, "z": 0, "w": -0.81914 }, "scale": { "x": 1.52023, "y": 1.52023, "z": 1.52023 } }
    },
    {
      "uuid": "7fa5b09e-ca4e-440a-8de6-45b0bf34fdce",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 6",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": 8.6, "y": -0.12, "z": -21 }, "rotation": { "x": 0, "y": 0.97508, "z": 0, "w": 0.22187 }, "scale": { "x": 1.56277, "y": 1.56277, "z": 1.56277 } }
    },
    {
      "uuid": "1bf7b35b-35df-4dd8-b0b0-27bff7a03f6b",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 7",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": 18, "y": -0.12, "z": -18.5 }, "rotation": { "x": 0, "y": 0.9722, "z": 0, "w": 0.23415 }, "scale": { "x": 1.11121, "y": 1.11121, "z": 1.11121 } }
    },
    {
      "uuid": "8f6d7dd7-e927-46c4-b14d-5e80427ddb16",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 8",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": 17.8, "y": -0.12, "z": -4.6 }, "rotation": { "x": 0, "y": 0.47567, "z": 0, "w": -0.87962 }, "scale": { "x": 1.27111, "y": 1.27111, "z": 1.27111 } }
    },
    {
      "uuid": "af82390d-4786-47c2-bc18-201a54fb79c2",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 9",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": 19.5, "y": -0.12, "z": 1.8 }, "rotation": { "x": 0, "y": 0.66459, "z": 0, "w": -0.74721 }, "scale": { "x": 1.23444, "y": 1.23444, "z": 1.23444 } }
    },
    {
      "uuid": "ce61b4e3-cc17-4d70-917c-f8775ada4464",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 10",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": 22, "y": -0.12, "z": -14 }, "rotation": { "x": 0, "y": 0.51548, "z": 0, "w": -0.8569 }, "scale": { "x": 1.06376, "y": 1.06376, "z": 1.06376 } }
    },
    {
      "uuid": "408baaba-ff41-4f82-a982-c6f7ad82cc4b",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 11",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -21, "y": -0.12, "z": -17 }, "rotation": { "x": 0, "y": 0.78369, "z": 0, "w": -0.62115 }, "scale": { "x": 1.36097, "y": 1.36097, "z": 1.36097 } }
    },
    {
      "uuid": "1a05bb8b-80cc-4944-b1ef-218860dad984",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 12",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": -3.6, "y": -0.12, "z": -28 }, "rotation": { "x": 0, "y": 0.50105, "z": 0, "w": 0.86542 }, "scale": { "x": 1.31293, "y": 1.31293, "z": 1.31293 } }
    },
    {
      "uuid": "c0e01e4e-0ff1-4930-bd3b-66e19e707175",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 13",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": 6, "y": -0.12, "z": -30 }, "rotation": { "x": 0, "y": 0.91598, "z": 0, "w": 0.40122 }, "scale": { "x": 1.06571, "y": 1.06571, "z": 1.06571 } }
    },
    {
      "uuid": "54b52c5c-719a-4d03-98c5-40f736a5dea3",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 14",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": 27, "y": -0.12, "z": -2 }, "rotation": { "x": 0, "y": 0.28065, "z": 0, "w": -0.95981 }, "scale": { "x": 1.06368, "y": 1.06368, "z": 1.06368 } }
    },
    {
      "uuid": "5d452e4f-0b8c-4612-9fb1-ad19632c205b",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 15",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -27, "y": -0.12, "z": -4 }, "rotation": { "x": 0, "y": 0.99158, "z": 0, "w": 0.12951 }, "scale": { "x": 1.44524, "y": 1.44524, "z": 1.44524 } }
    },
    {
      "uuid": "f2c63e8b-2ea2-4cc6-b12a-7b9f908c0ced",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 16",
      "instance": "{{Asset:scenes/pointed-tree.json}}",
      "Transform3D": { "position": { "x": 16, "y": -0.12, "z": -30 }, "rotation": { "x": 0, "y": 0.73623, "z": 0, "w": -0.67673 }, "scale": { "x": 1.21345, "y": 1.21345, "z": 1.21345 } }
    },
    {
      "uuid": "3f35bebd-7797-4eb2-a2d9-6ad5a1005675",
      "parent": "6b7c9a9e-88b0-45a1-b6ac-dbda07a1b1b9",
      "name": "Tree 17",
      "instance": "{{Asset:scenes/round-tree.json}}",
      "Transform3D": { "position": { "x": -22, "y": -0.12, "z": -28 }, "rotation": { "x": 0, "y": 0.32983, "z": 0, "w": 0.94404 }, "scale": { "x": 1.14022, "y": 1.14022, "z": 1.14022 } }
    },
    {
      "uuid": "a9856cdc-bec2-4494-808c-117fbd438e91",
      "name": "Air",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Yard.wav}}", "volume_db": -20, "loop": true, "autoplay": true }
    },
    {
      "uuid": "7b589e1d-e7fe-4be4-8be8-1f41c99b5015",
      "name": "Interface",
      "CanvasLayer": { "layer": 1 },
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore", "theme": "{{Asset:Assets/Theme.json}}" },
      "scripts": [
        { "type": "{{Namespace}}.Quit" },
        { "type": "{{Namespace}}.Keys", "Balls": "aa0d9574-c2ab-45f4-818e-de4ff4a65f26", "Start": "c3f621f4-5da9-428e-ae36-dfe1b093b85a", "Again": "0bef451b-c4c9-4e28-b286-89d5d4c7be09", "Steer": "16c07766-71ed-4f87-b825-43feb34cc4ae", "Source": "9aa8359c-67c5-4fbf-b4a2-6d37e7cbd5e3", "Sound": "03014b32-8a67-437a-94be-b46303834efe" }
      ]
    },
    {
      "uuid": "4bce73ec-8aea-4471-afb6-00fb4a2eeee3",
      "parent": "7b589e1d-e7fe-4be4-8be8-1f41c99b5015",
      "name": "Below",
      "Control": { "position": "anchored", "anchor_left": 0.03, "anchor_right": 0.97, "anchor_top": 1, "anchor_bottom": 1, "offset_top": -14, "offset_bottom": -14, "grow_vertical": "begin", "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "center", "separation": 9 }
    },
    {
      "uuid": "8d30b31c-ed3d-4224-9a0b-454cb1912130",
      "parent": "4bce73ec-8aea-4471-afb6-00fb4a2eeee3",
      "name": "Hints",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_x": "center", "separation": 9 }
    },
    {
      "uuid": "16c07766-71ed-4f87-b825-43feb34cc4ae",
      "parent": "8d30b31c-ed3d-4224-9a0b-454cb1912130",
      "name": "Steer",
      "Control": { "type_variation": "Pill", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "scripts": [ { "type": "{{Namespace}}.KeyHint", "Action": "steer_forward", "Keys": "W A S D", "Pad": "Left stick", "Cap": "4bfeb178-a735-4df8-b918-8418f688788e", "Words": "688559ba-d565-4521-9e0e-1c90d1e68291" } ]
    },
    {
      "uuid": "78fa5e03-3d46-43ec-b5df-0338ff3b9ca4",
      "parent": "16c07766-71ed-4f87-b825-43feb34cc4ae",
      "name": "Row",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 9 }
    },
    {
      "uuid": "bf901a98-d47c-46a1-bb45-db8499cc4b5d",
      "parent": "78fa5e03-3d46-43ec-b5df-0338ff3b9ca4",
      "name": "Cap",
      "Control": { "type_variation": "KeyCap", "mouse_filter": "ignore" },
      "PanelContainer": {}
    },
    {
      "uuid": "4bfeb178-a735-4df8-b918-8418f688788e",
      "parent": "bf901a98-d47c-46a1-bb45-db8499cc4b5d",
      "name": "Key",
      "Control": { "type_variation": "Key", "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none" }
    },
    {
      "uuid": "688559ba-d565-4521-9e0e-1c90d1e68291",
      "parent": "78fa5e03-3d46-43ec-b5df-0338ff3b9ca4",
      "name": "Words",
      "Control": { "type_variation": "Words", "mouse_filter": "ignore" },
      "Label": { "text": "Drive", "wrap": "none" }
    },
    {
      "uuid": "c3f621f4-5da9-428e-ae36-dfe1b093b85a",
      "parent": "8d30b31c-ed3d-4224-9a0b-454cb1912130",
      "name": "Start",
      "Control": { "type_variation": "Pill", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "scripts": [ { "type": "{{Namespace}}.KeyHint", "Action": "start", "Cap": "d147c6c8-320f-47c9-8e77-d08d8014b010", "Words": "0a4ecf1a-956f-401a-9e55-f0ad3b987011" } ]
    },
    {
      "uuid": "b013c5e0-a45e-4957-a73b-9ef9a911ea95",
      "parent": "c3f621f4-5da9-428e-ae36-dfe1b093b85a",
      "name": "Row",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 9 }
    },
    {
      "uuid": "9f9bbf95-6877-4381-8fcb-83b98484792e",
      "parent": "b013c5e0-a45e-4957-a73b-9ef9a911ea95",
      "name": "Cap",
      "Control": { "type_variation": "KeyCap", "mouse_filter": "ignore" },
      "PanelContainer": {}
    },
    {
      "uuid": "d147c6c8-320f-47c9-8e77-d08d8014b010",
      "parent": "9f9bbf95-6877-4381-8fcb-83b98484792e",
      "name": "Key",
      "Control": { "type_variation": "Key", "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none" }
    },
    {
      "uuid": "0a4ecf1a-956f-401a-9e55-f0ad3b987011",
      "parent": "b013c5e0-a45e-4957-a73b-9ef9a911ea95",
      "name": "Words",
      "Control": { "type_variation": "Words", "mouse_filter": "ignore" },
      "Label": { "text": "Start", "wrap": "none" }
    },
    {
      "uuid": "0bef451b-c4c9-4e28-b286-89d5d4c7be09",
      "parent": "8d30b31c-ed3d-4224-9a0b-454cb1912130",
      "name": "Again",
      "Control": { "type_variation": "Pill", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "scripts": [ { "type": "{{Namespace}}.KeyHint", "Action": "again", "Cap": "5fc808d0-42d9-43fb-8c9c-2b01d857cd7d", "Words": "8d4a8641-0d60-4936-ac02-b40bf52cfd49" } ]
    },
    {
      "uuid": "488dca65-dab7-4a52-bdc9-1c12264f9c0f",
      "parent": "0bef451b-c4c9-4e28-b286-89d5d4c7be09",
      "name": "Row",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 9 }
    },
    {
      "uuid": "012f7e40-5b46-45ae-8690-18b35923a5a2",
      "parent": "488dca65-dab7-4a52-bdc9-1c12264f9c0f",
      "name": "Cap",
      "Control": { "type_variation": "KeyCap", "mouse_filter": "ignore" },
      "PanelContainer": {}
    },
    {
      "uuid": "5fc808d0-42d9-43fb-8c9c-2b01d857cd7d",
      "parent": "012f7e40-5b46-45ae-8690-18b35923a5a2",
      "name": "Key",
      "Control": { "type_variation": "Key", "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none" }
    },
    {
      "uuid": "8d4a8641-0d60-4936-ac02-b40bf52cfd49",
      "parent": "488dca65-dab7-4a52-bdc9-1c12264f9c0f",
      "name": "Words",
      "Control": { "type_variation": "Words", "mouse_filter": "ignore" },
      "Label": { "text": "Set it up again", "wrap": "none" }
    },
    {
      "uuid": "9c543fca-d156-4d13-8ab7-a5fd62434f87",
      "parent": "8d30b31c-ed3d-4224-9a0b-454cb1912130",
      "name": "Throw",
      "Control": { "type_variation": "Pill", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "scripts": [ { "type": "{{Namespace}}.KeyHint", "Action": "throw", "Keys": "Click", "Pad": "Right trigger", "Cap": "c673a129-e71c-46ca-80e9-b9f7899f63f6", "Words": "6c96390f-55c2-4ea7-b51a-d1ecda6404fe" } ]
    },
    {
      "uuid": "f975bc84-8789-4e43-9e2d-6ea10036686b",
      "parent": "9c543fca-d156-4d13-8ab7-a5fd62434f87",
      "name": "Row",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 9 }
    },
    {
      "uuid": "3fb43fd1-c6a5-4f55-b8ed-ab3912dfc87c",
      "parent": "f975bc84-8789-4e43-9e2d-6ea10036686b",
      "name": "Cap",
      "Control": { "type_variation": "KeyCap", "mouse_filter": "ignore" },
      "PanelContainer": {}
    },
    {
      "uuid": "c673a129-e71c-46ca-80e9-b9f7899f63f6",
      "parent": "3fb43fd1-c6a5-4f55-b8ed-ab3912dfc87c",
      "name": "Key",
      "Control": { "type_variation": "Key", "mouse_filter": "ignore" },
      "Label": { "text": "", "wrap": "none" }
    },
    {
      "uuid": "6c96390f-55c2-4ea7-b51a-d1ecda6404fe",
      "parent": "f975bc84-8789-4e43-9e2d-6ea10036686b",
      "name": "Words",
      "Control": { "type_variation": "Words", "mouse_filter": "ignore" },
      "Label": { "text": "Throw a ball, or hold and throw it harder", "wrap": "none" }
    },
    {
      "uuid": "6fbfb6bc-70bb-490e-98b2-eba21672d729",
      "parent": "4bce73ec-8aea-4471-afb6-00fb4a2eeee3",
      "name": "Card",
      "Control": { "type_variation": "Card", "mouse_filter": "ignore" },
      "PanelContainer": {}
    },
    {
      "uuid": "868ed588-46e8-4db4-a971-646b8f825b41",
      "parent": "6fbfb6bc-70bb-490e-98b2-eba21672d729",
      "name": "Lines",
      "Control": { "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "center", "separation": 2 }
    },
    {
      "uuid": "bf2923df-3066-4a4b-b7b9-e582eaf56199",
      "parent": "868ed588-46e8-4db4-a971-646b8f825b41",
      "name": "Title",
      "Control": { "type_variation": "Title", "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" }
    },
    {
      "uuid": "6b47a8fd-f103-4593-a84e-cf10c26dc387",
      "parent": "868ed588-46e8-4db4-a971-646b8f825b41",
      "name": "About",
      "Control": { "type_variation": "About", "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" }
    },
    {
      "uuid": "9aa8359c-67c5-4fbf-b4a2-6d37e7cbd5e3",
      "parent": "868ed588-46e8-4db4-a971-646b8f825b41",
      "name": "Source",
      "Control": { "type_variation": "Source", "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" }
    }
  ]
}
