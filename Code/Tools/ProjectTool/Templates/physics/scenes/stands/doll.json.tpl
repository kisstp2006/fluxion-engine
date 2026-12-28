{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "65214f85-7732-48a0-a449-bf5b51b52374",
      "name": "Doll",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Doll", "About": "Eleven pieces of wood in ten joints. A hinge is a knee, and a joint that turns every way is a hip, as far as its limits let it.", "Source": "scenes/stands/doll.json: raise the Swing of a Joint3D with Limit Swing, and that joint is broken.", "Distance": 7.4, "Middle": 0.25 },
        { "type": "{{Namespace}}.Experiment", "Does": "Push it down the stairs" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "f4df06f0-7939-4205-8cab-22d50d3a4753", "call": "{{Namespace}}.LetsGo.LetGo" },
        { "on": "Experiment.Started", "to": "e0c16dde-518d-4558-a403-ea1c3d837bb3", "call": "{{Namespace}}.Kick.Give" }
      ]
    },
    {
      "uuid": "cb7eeca0-031a-467d-a334-2ed556214162",
      "parent": "65214f85-7732-48a0-a449-bf5b51b52374",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "2440dc29-07b0-4711-b003-4c2cb7ec2f7b",
      "parent": "65214f85-7732-48a0-a449-bf5b51b52374",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Doll.png}}", "size": { "x": 1.5641, "y": 1.5641, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "parent": "65214f85-7732-48a0-a449-bf5b51b52374",
      "name": "Stairs",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.3 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Stairs.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "98efe2ec-f35f-4528-a07e-f1e8182b153f",
      "parent": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "name": "Step 1",
      "Transform3D": { "position": { "x": -1.8, "y": 0.6, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.7, "y": 0.6, "z": 0.88 } }
    },
    {
      "uuid": "9e2f466c-8e84-45f5-a397-8ea61e9f5d2f",
      "parent": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "name": "Step 2",
      "Transform3D": { "position": { "x": -0.905, "y": 0.48, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.245, "y": 0.48, "z": 0.88 } }
    },
    {
      "uuid": "fd9e4768-a005-414c-91cc-ee62de7dc66c",
      "parent": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "name": "Step 3",
      "Transform3D": { "position": { "x": -0.465, "y": 0.36, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.245, "y": 0.36, "z": 0.88 } }
    },
    {
      "uuid": "5983e6ea-206f-41f6-9bbe-59bddd1ce56c",
      "parent": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "name": "Step 4",
      "Transform3D": { "position": { "x": -0.025, "y": 0.24, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.245, "y": 0.24, "z": 0.88 } }
    },
    {
      "uuid": "86eb0737-61f9-4f95-bd77-ada36ad24edf",
      "parent": "3234ab9e-3ae7-4163-8941-44c0a07ef811",
      "name": "Step 5",
      "Transform3D": { "position": { "x": 0.415, "y": 0.12, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.245, "y": 0.12, "z": 0.88 } }
    },
    {
      "uuid": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "parent": "65214f85-7732-48a0-a449-bf5b51b52374",
      "name": "Doll",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.LetsGo" } ]
    },
    {
      "uuid": "76212765-6e55-4dd4-8f28-5d4552c0e4b4",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Hips",
      "Transform3D": { "position": { "x": -1.5, "y": 1.962, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll hips.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "extents": { "x": 0.12, "y": 0.08, "z": 0.08 }, "density": 450, "friction": 0.6 }
    },
    {
      "uuid": "e0c16dde-518d-4558-a403-ea1c3d837bb3",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Chest",
      "Transform3D": { "position": { "x": -1.5, "y": 2.252, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll chest.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "extents": { "x": 0.14, "y": 0.15, "z": 0.09 }, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "76212765-6e55-4dd4-8f28-5d4552c0e4b4", "position": { "x": 0, "y": -0.19, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": 0, "y": 0.1, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 0.5, "limit_twist": true, "twist_lower": -0.5, "twist_upper": 0.5 },
      "scripts": [
        { "type": "{{Namespace}}.Kick", "Speed": [2.1, 0.3, 0.1] },
        { "type": "{{Namespace}}.Knocks" }
      ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -5, "pitch": 0.8 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "1dec5c49-a555-41cb-b8b6-4cd6af2132bd",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Head",
      "Transform3D": { "position": { "x": -1.5, "y": 2.587, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll head.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "sphere", "radius": 0.115, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "e0c16dde-518d-4558-a403-ea1c3d837bb3", "position": { "x": 0, "y": -0.135, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": 0, "y": 0.2, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 0.6, "limit_twist": true, "twist_lower": -0.9, "twist_upper": 0.9 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wood.wav}}", "volume_db": -7, "pitch": 1.2 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "a4f691df-acae-4b99-98d8-e46d3b79640b",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Left upper arm",
      "Transform3D": { "position": { "x": -1.71496, "y": 2.2479, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.05996, "w": 0.9982 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll upper arm.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.045, "height": 0.25, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "e0c16dde-518d-4558-a403-ea1c3d837bb3", "position": { "x": 0, "y": 0.125, "z": 0 }, "connected_position": { "x": -0.2, "y": 0.12, "z": 0 } }
    },
    {
      "uuid": "27a49dcc-fe5b-4864-8c49-0e72d5532bf1",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Left lower arm",
      "Transform3D": { "position": { "x": -1.74429, "y": 2.00466, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.05996, "w": 0.9982 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll lower arm.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.04, "height": 0.32, "offset": { "x": 0, "y": -0.04, "z": 0 }, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "a4f691df-acae-4b99-98d8-e46d3b79640b", "position": { "x": 0, "y": 0.12, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": 0, "y": -0.125, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 1.6, "limit_twist": true, "twist_lower": -0.6, "twist_upper": 0.6 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Click.wav}}", "volume_db": -10, "pitch": 0.8 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "eee6e86c-0b7b-4014-9fae-3c61592c2420",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Left upper leg",
      "Transform3D": { "position": { "x": -1.585, "y": 1.752, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll upper leg.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.06, "height": 0.32, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "76212765-6e55-4dd4-8f28-5d4552c0e4b4", "position": { "x": 0, "y": 0.16, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": -0.085, "y": -0.05, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 1.1, "limit_twist": true, "twist_lower": -0.4, "twist_upper": 0.4 }
    },
    {
      "uuid": "fea49c83-1de3-4b08-b5f3-8d58a24689ae",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Left lower leg",
      "Transform3D": { "position": { "x": -1.585, "y": 1.432, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll lower leg.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.048, "height": 0.32, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "hinge", "connected": "eee6e86c-0b7b-4014-9fae-3c61592c2420", "position": { "x": 0, "y": 0.16, "z": 0 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": 0, "y": -0.16, "z": 0 }, "connected_rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "limit_twist": true, "twist_lower": 0, "twist_upper": 2.3 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Click.wav}}", "volume_db": -10, "pitch": 0.7 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "e2465f56-1e6d-4d8d-be20-12d301271b17",
      "parent": "fea49c83-1de3-4b08-b5f3-8d58a24689ae",
      "name": "Foot",
      "Transform3D": { "position": { "x": 0, "y": -0.19, "z": 0.045 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.035, "z": 0.1 }, "density": 450, "friction": 0.6 }
    },
    {
      "uuid": "90422f20-eb96-432a-8c5a-6c4314b8c24a",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Right upper arm",
      "Transform3D": { "position": { "x": -1.21107, "y": 2.45984, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": 0.92269, "w": 0.38554 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll upper arm.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.045, "height": 0.25, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "e0c16dde-518d-4558-a403-ea1c3d837bb3", "position": { "x": 0, "y": 0.125, "z": 0 }, "connected_position": { "x": 0.2, "y": 0.12, "z": 0 } }
    },
    {
      "uuid": "de18b2ae-0c87-426d-99ec-693e58095834",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Right lower arm",
      "Transform3D": { "position": { "x": -1.09342, "y": 2.66419, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": 0.99271, "w": 0.1205 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll lower arm.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.04, "height": 0.32, "offset": { "x": 0, "y": -0.04, "z": 0 }, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "90422f20-eb96-432a-8c5a-6c4314b8c24a", "position": { "x": 0, "y": 0.12, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": 0, "y": -0.125, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 1.6, "limit_twist": true, "twist_lower": -0.6, "twist_upper": 0.6 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Click.wav}}", "volume_db": -10, "pitch": 0.8 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "91a19ae4-7cc9-45dc-bbe9-8bd19bd2df96",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Right upper leg",
      "Transform3D": { "position": { "x": -1.415, "y": 1.752, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll upper leg.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.06, "height": 0.32, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "ball", "connected": "76212765-6e55-4dd4-8f28-5d4552c0e4b4", "position": { "x": 0, "y": 0.16, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "connected_position": { "x": 0.085, "y": -0.05, "z": 0 }, "connected_rotation": { "x": 0, "y": 0, "z": -0.70711, "w": 0.70711 }, "limit_swing": true, "swing": 1.1, "limit_twist": true, "twist_lower": -0.4, "twist_upper": 0.4 }
    },
    {
      "uuid": "1012c3a6-05ed-4304-a8fa-adb83ca3f74c",
      "parent": "f4df06f0-7939-4205-8cab-22d50d3a4753",
      "name": "Right lower leg",
      "Transform3D": { "position": { "x": -1.415, "y": 1.432, "z": -0.3 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Doll lower leg.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 1.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.048, "height": 0.32, "density": 450, "friction": 0.6 },
      "Joint3D": { "kind": "hinge", "connected": "91a19ae4-7cc9-45dc-bbe9-8bd19bd2df96", "position": { "x": 0, "y": 0.16, "z": 0 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": 0, "y": -0.16, "z": 0 }, "connected_rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "limit_twist": true, "twist_lower": 0, "twist_upper": 2.3 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Click.wav}}", "volume_db": -10, "pitch": 0.7 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "188e5201-8bcf-4294-8e54-b72739b701be",
      "parent": "1012c3a6-05ed-4304-a8fa-adb83ca3f74c",
      "name": "Foot",
      "Transform3D": { "position": { "x": 0, "y": -0.19, "z": 0.045 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.035, "z": 0.1 }, "density": 450, "friction": 0.6 }
    }
  ]
}
