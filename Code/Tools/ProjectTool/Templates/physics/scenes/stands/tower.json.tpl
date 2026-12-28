{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Tower",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Tower", "About": "Twenty-one parts that only stand on each other: nothing holds them together. How many balls does it take?", "Source": "Each is a RigidBody3D with a Collider3D, as heavy as its Density says: scenes/pillar.json, scenes/plate.json.", "Distance": 8, "Middle": 0.35, "Climb": 0.54 },
        { "type": "{{Namespace}}.Experiment", "Does": "Roll the iron ball", "OnlyOnce": true }
      ],
      "connections": [ { "on": "Experiment.Started", "to": "b2ad480e-ea76-4578-b010-bc3721fa3e14", "call": "{{Namespace}}.Kick.Give" } ]
    },
    {
      "uuid": "2791ddda-1ba2-459b-80c7-cec290a3e7c8",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "8c016e42-bea2-4ee0-bc0b-2292178cd623",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Name",
      "Transform3D": { "position": { "x": -0.75, "y": 0, "z": 1.75 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Tower.png}}", "size": { "x": 2.13846, "y": 2.13846, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "eec3a185-2224-47be-8b07-c9f4c7669c24",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 1",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 0.248, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "7cdc8270-8587-47c1-a214-4a3cf4279036",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 2",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 0.248, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "90b26892-bf07-45f6-85f9-763165549d1a",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 3",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 0.248, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "bf002d2b-e2d0-47f0-a00e-e80c2169d3d6",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 4",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 0.248, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "95e95a67-97bf-4875-b19d-44464fd418dd",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Plate 1",
      "instance": "{{Asset:scenes/plate.json}}",
      "Transform3D": { "position": { "x": 0.55, "y": 0.546, "z": -0.4 }, "interpolate": true }
    },
    {
      "uuid": "bcc5f0aa-41b0-4ff3-b98b-615c73b10f15",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 5",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 0.844, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "6d2f5d67-644d-48a1-87ba-df9fbeb5c7f4",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 6",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 0.844, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "6258b8bf-2dcd-426e-9001-68be7848fb3d",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 7",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 0.844, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "eec4ffe7-66fe-466d-9345-103326efd021",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 8",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 0.844, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "4275db5b-499b-4681-a81c-120d20f9e40d",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Plate 2",
      "instance": "{{Asset:scenes/plate.json}}",
      "Transform3D": { "position": { "x": 0.55, "y": 1.142, "z": -0.4 }, "interpolate": true }
    },
    {
      "uuid": "1bfd9121-a013-4f0d-8837-792fcf5aeba5",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 9",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 1.44, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "9140ed9a-a897-47e9-9e71-13f8eb76d471",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 10",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 1.44, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "b46eb9a2-baa6-4b45-acd1-19e6a7c7edf9",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 11",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 1.44, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "34698f6b-a7b5-49d5-99ea-3058d963cc99",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 12",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 1.44, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "01db2e65-f513-4961-8709-4d0a1ff10c85",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Plate 3",
      "instance": "{{Asset:scenes/plate.json}}",
      "Transform3D": { "position": { "x": 0.55, "y": 1.738, "z": -0.4 }, "interpolate": true }
    },
    {
      "uuid": "cf6530b2-6422-4d83-9f1d-9dd728de6fb0",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 13",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 2.036, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "a0341083-2050-4c35-8561-ee5fbbf815eb",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 14",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 2.036, "z": -0.91 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "3cad1abe-acf4-46fa-95d2-014d1a63031d",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 15",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 0.04, "y": 2.036, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "9f0ffa6a-0e33-4be3-a0aa-09c3de702f36",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Pillar 16",
      "instance": "{{Asset:scenes/pillar.json}}",
      "Transform3D": { "position": { "x": 1.06, "y": 2.036, "z": 0.11 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "09c06641-2504-46da-a76e-ac4bdede471e",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Plate 4",
      "instance": "{{Asset:scenes/plate.json}}",
      "Transform3D": { "position": { "x": 0.55, "y": 2.334, "z": -0.4 }, "interpolate": true }
    },
    {
      "uuid": "958b6671-8db4-4959-aa97-84c42361e544",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Roof",
      "Transform3D": { "position": { "x": 0.55, "y": 2.582, "z": -0.4 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Roof.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": {},
      "Collider3D": { "shape": "convex", "mesh": "{{Asset:Assets/Forms/Roof.glb}}#mesh/0", "friction": 0.7, "density": 220 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Heavy.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "b2ad480e-ea76-4578-b010-bc3721fa3e14",
      "parent": "68b43cc9-7896-4686-b8d4-91220cc6fc7c",
      "name": "Iron ball",
      "Transform3D": { "position": { "x": -2.45, "y": 0.36, "z": 0.1 }, "rotation": { "x": 0, "y": 0, "z": -0.29552, "w": 0.95534 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Iron ball.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Iron.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.5, "linear_damp": 0.1 },
      "Collider3D": { "shape": "sphere", "radius": 0.36, "density": 1500, "friction": 0.6 },
      "scripts": [
        { "type": "{{Namespace}}.Kick", "Speed": [6.5, 0, 0], "Turn": [0, 0, -18] },
        { "type": "{{Namespace}}.Knocks" }
      ],
      "connections": [
        { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" },
        { "on": "Knocks.Knocked", "to": "950a53fe-4d3b-40b6-b32b-653665ab29ed", "call": "{{Namespace}}.Puffs.Give", "with": { "force": { "from": "Force" }, "push": { "from": "Push" } } }
      ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Iron.wav}}", "volume_db": -4 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "950a53fe-4d3b-40b6-b32b-653665ab29ed",
      "parent": "b2ad480e-ea76-4578-b010-bc3721fa3e14",
      "name": "Dust",
      "Transform3D": {},
      "Particles3D": { "emitting": false, "amount": 1, "lifetime": 0.7, "randomness": 0.5, "emission_shape": "sphere", "emission_radius": 0.08, "direction": { "x": 0, "y": 1, "z": 0 }, "spread": 1.5, "speed_min": 0.3, "speed_max": 1.1, "damping_min": 1.5, "damping_max": 2.5, "gravity": { "x": 0, "y": -0.4, "z": 0 }, "size": 0.13, "scale_min": 0.5, "scale_end": 2, "color": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0.5 }, "color_end": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Puffs", "Radius": 0.36 } ]
    }
  ]
}
