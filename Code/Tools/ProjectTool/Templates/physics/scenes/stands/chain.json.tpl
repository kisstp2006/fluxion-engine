{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Chain",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Chain", "About": "Nine links, each held to the next by a joint that turns every way, and a ball of iron at the end.", "Source": "Take the Joint3D off one link in scenes/stands/chain.json, and that is where it breaks. The ball is held by being kinematic.", "Distance": 8.6, "Middle": 0.4 },
        { "type": "{{Namespace}}.Experiment", "Does": "Let the ball go" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "d666f31e-4980-4743-8714-d31fb15ef2cb", "call": "{{Namespace}}.LetsGo.LetGo" },
        { "on": "Experiment.Started", "to": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "d2b43b1b-0a52-41a8-b8fc-8a7f330a8029",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "1321602f-761b-4ee7-b6c5-9f4fd07eeaa9",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Chain.png}}", "size": { "x": 1.70769, "y": 1.70769, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Frame",
      "Transform3D": { "position": { "x": -0.45, "y": 0, "z": -0.3 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Swing frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Steel", "material": "{{Asset:Assets/Materials/Steel.mat3d}}" } ] },
      "RigidBody3D": { "type": "static" },
      "Collider3D": { "extents": { "x": 0.09, "y": 0.09, "z": 1.6 }, "offset": { "x": 0, "y": 3.3, "z": 0 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Chains.wav}}", "volume_db": -6 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "0238b3bb-fd67-475b-91d0-add1b478dd7a",
      "parent": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade",
      "name": "Leg",
      "Transform3D": { "position": { "x": -0.4, "y": 1.65, "z": -1.41 }, "rotation": { "x": 0.01779, "y": 0, "z": -0.11858, "w": 0.99278 } },
      "Collider3D": { "shape": "capsule", "radius": 0.075, "height": 3.39771 }
    },
    {
      "uuid": "417863b0-25fa-4bb2-862f-4e094f039acf",
      "parent": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade",
      "name": "Leg",
      "Transform3D": { "position": { "x": 0.4, "y": 1.65, "z": -1.41 }, "rotation": { "x": 0.01779, "y": 0, "z": 0.11858, "w": 0.99278 } },
      "Collider3D": { "shape": "capsule", "radius": 0.075, "height": 3.39771 }
    },
    {
      "uuid": "4fb4a5eb-6c1a-4333-98d7-e06595a46539",
      "parent": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade",
      "name": "Leg",
      "Transform3D": { "position": { "x": -0.4, "y": 1.65, "z": 1.41 }, "rotation": { "x": -0.01779, "y": 0, "z": -0.11858, "w": 0.99278 } },
      "Collider3D": { "shape": "capsule", "radius": 0.075, "height": 3.39771 }
    },
    {
      "uuid": "26c052ae-e101-4036-a72c-8d8da3ad575e",
      "parent": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade",
      "name": "Leg",
      "Transform3D": { "position": { "x": 0.4, "y": 1.65, "z": 1.41 }, "rotation": { "x": -0.01779, "y": 0, "z": 0.11858, "w": 0.99278 } },
      "Collider3D": { "shape": "capsule", "radius": 0.075, "height": 3.39771 }
    },
    {
      "uuid": "298bba54-675e-4b5c-9656-cb4c24e6f713",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 1",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -0.54155, "y": 3.22242, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.4204, "w": 0.90734 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "a6cb2dc1-c8b8-4ca0-ae6f-8ea749c48ade", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": 3.3, "z": 0 } }
    },
    {
      "uuid": "1d23b847-464e-45c9-bc09-7042b6943988",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 2",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -0.72817, "y": 3.07162, "z": -0.3 }, "rotation": { "x": 0.31221, "y": 0.63445, "z": -0.31221, "w": 0.63445 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "298bba54-675e-4b5c-9656-cb4c24e6f713", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "02f61c60-e92b-4b41-80dd-87196b50d696",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 3",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -0.92191, "y": 2.93009, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.46404, "w": 0.88581 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "1d23b847-464e-45c9-bc09-7042b6943988", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "7a1a452e-269f-400d-b86f-4800e36558dc",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 4",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -1.12277, "y": 2.79891, "z": -0.3 }, "rotation": { "x": 0.34501, "y": 0.61723, "z": -0.34501, "w": 0.61723 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "02f61c60-e92b-4b41-80dd-87196b50d696", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "01ee7488-4106-4f13-9300-69617b83c985",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 5",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -1.33069, "y": 2.67922, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.51309, "w": 0.85834 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "7a1a452e-269f-400d-b86f-4800e36558dc", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "bd18157e-f7dc-4ac5-ab33-309844dd5518",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 6",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -1.5454, "y": 2.57225, "z": -0.3 }, "rotation": { "x": 0.38146, "y": 0.59539, "z": -0.38146, "w": 0.59539 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "01ee7488-4106-4f13-9300-69617b83c985", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "d45655c9-a6bf-4f7c-b4e9-8f178bb189d6",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 7",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -1.76649, "y": 2.47921, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.56686, "w": 0.82381 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "bd18157e-f7dc-4ac5-ab33-309844dd5518", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "28568718-14d5-4cc5-8a1c-7d0a68b10a61",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 8",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -1.99334, "y": 2.40131, "z": -0.3 }, "rotation": { "x": 0.42076, "y": 0.5683, "z": -0.42076, "w": 0.5683 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "d45655c9-a6bf-4f7c-b4e9-8f178bb189d6", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "a6cdf011-e51d-4253-9f95-0954fd85b0f8",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Link 9",
      "instance": "{{Asset:scenes/link.json}}",
      "Transform3D": { "position": { "x": -2.22513, "y": 2.33966, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.62371, "w": 0.78165 }, "interpolate": true },
      "Joint3D": { "kind": "ball", "connected": "28568718-14d5-4cc5-8a1c-7d0a68b10a61", "position": { "x": 0, "y": 0.12, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } }
    },
    {
      "uuid": "d666f31e-4980-4743-8714-d31fb15ef2cb",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Iron ball",
      "Transform3D": { "position": { "x": -2.73215, "y": 2.22423, "z": -0.3 }, "rotation": { "x": 0, "y": 0, "z": -0.62371, "w": 0.78165 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Iron ball.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Iron.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "angular_damp": 0.4 },
      "Collider3D": { "shape": "sphere", "radius": 0.36, "density": 380, "friction": 0.4 },
      "Joint3D": { "kind": "ball", "connected": "a6cdf011-e51d-4253-9f95-0954fd85b0f8", "position": { "x": 0, "y": 0.4, "z": 0 }, "connected_position": { "x": 0, "y": -0.12, "z": 0 } },
      "scripts": [
        { "type": "{{Namespace}}.LetsGo" },
        { "type": "{{Namespace}}.Knocks", "Loudest": 3 }
      ],
      "connections": [
        { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" },
        { "on": "Knocks.Knocked", "to": "aafc4de9-18a9-4680-8dfe-797d2c72fb22", "call": "{{Namespace}}.Puffs.Give", "with": { "force": { "from": "Force" }, "push": { "from": "Push" } } }
      ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Iron.wav}}", "volume_db": -4 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "aafc4de9-18a9-4680-8dfe-797d2c72fb22",
      "parent": "d666f31e-4980-4743-8714-d31fb15ef2cb",
      "name": "Dust",
      "Transform3D": {},
      "Particles3D": { "emitting": false, "amount": 1, "lifetime": 0.7, "randomness": 0.5, "emission_shape": "sphere", "emission_radius": 0.08, "direction": { "x": 0, "y": 1, "z": 0 }, "spread": 1.5, "speed_min": 0.3, "speed_max": 1.1, "damping_min": 1.5, "damping_max": 2.5, "gravity": { "x": 0, "y": -0.4, "z": 0 }, "size": 0.13, "scale_min": 0.5, "scale_end": 2, "color": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0.5 }, "color_end": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Puffs", "Radius": 0.36 } ]
    },
    {
      "uuid": "ea72e275-27d1-49f8-8ae1-7205e2176331",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 1",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.123, "z": -1.0545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "95f5cb85-5d97-49af-8752-c202bfcf3b04",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 2",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.123, "z": -0.5515 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "e72aab58-27d7-4411-81cd-27cf4c7e3442",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 3",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.123, "z": -0.0485 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "2881344d-30b9-4a99-b03a-449c1ef6bcff",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 4",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.123, "z": 0.4545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "877b3e25-685f-49d3-9a46-3cce019a5bcc",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 5",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.371, "z": -0.803 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "4ac30220-f33d-4089-9dd1-4508cc47f101",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 6",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.371, "z": -0.3 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "79baeecf-b326-469e-b7f7-6ec41e399075",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 7",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.371, "z": 0.203 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "f76f6430-f2b5-4f8d-b2c4-e4743514b12c",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 1 behind",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.371, "z": -1.18201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "e75efa28-4c16-4df2-aba2-47c181cb5985",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 1 in front",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.371, "z": 0.58201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "5ea05aa5-581b-4565-a441-5f56004f5e8a",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 8",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.619, "z": -1.0545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "f0fdb08f-aac9-457f-bcff-5992439d54b4",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 9",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.619, "z": -0.5515 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "77666ac1-ecd6-4f22-ab30-5a563e7385f2",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 10",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.619, "z": -0.0485 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "dab5185a-50bb-48ed-b9bf-ce3c1b2cc970",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 11",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.619, "z": 0.4545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "345bfa4b-fb8f-4c0d-81ac-80a54e5d1455",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 12",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.867, "z": -0.803 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "2beab43b-d662-49a3-859b-4c8f5fc2fb5c",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 13",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.867, "z": -0.3 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "f011d220-5996-4d11-9d63-cd093af38a96",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 14",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.867, "z": 0.203 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "07b7cb87-0dde-4391-bf3e-d3f2a3ef739f",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 3 behind",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.867, "z": -1.18201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "2c55ec48-8098-490e-b413-0fc12072d33d",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 3 in front",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 0.867, "z": 0.58201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "bd3e047d-1784-42a4-ac0f-8bb1d6140fc1",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 15",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.115, "z": -1.0545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "e2ef88fb-5888-48d7-a9cf-6fbde5be9793",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 16",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.115, "z": -0.5515 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "46ffd94f-4f68-46f6-a074-50dc25f72097",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 17",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.115, "z": -0.0485 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "c9f3370d-a3ad-4c71-9b1c-d2d580664760",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 18",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.115, "z": 0.4545 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "19c614dd-7a6a-407b-9ed8-f05856625b42",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 19",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.363, "z": -0.803 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "0b019e17-7f76-40a8-b2cf-29f18b6ab3a4",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 20",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.363, "z": -0.3 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "97ecc6ce-0f97-4e76-b3f4-29191ab5738c",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Brick 21",
      "instance": "{{Asset:scenes/brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.363, "z": 0.203 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "ac70b9c1-2067-4152-b82c-675efd59b91d",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 5 behind",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.363, "z": -1.18201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "e1de6d56-e447-4f78-8ba9-c185d6872f02",
      "parent": "07c3118c-8025-4d43-ba46-dc1839e809ff",
      "name": "Half brick 5 in front",
      "instance": "{{Asset:scenes/half-brick.json}}",
      "Transform3D": { "position": { "x": 1.05, "y": 1.363, "z": 0.58201 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    }
  ]
}
