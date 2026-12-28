{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Fast balls",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Fast balls", "About": "Forty metres a second: that is two thirds of a metre from step to step. The ball in front is never where the board is.", "Source": "The ghosts are where a ball was at each step. The one behind has Game/LooksAhead.cs, which asks before each step what is on its way.", "Distance": 7, "Middle": 0.1 },
        { "type": "{{Namespace}}.Experiment", "Does": "Shoot both", "OnlyOnce": true }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "218ada51-9c10-4f38-b1d7-741932bce68c", "call": "{{Namespace}}.Traces.TakeAway" },
        { "on": "Experiment.Started", "to": "218ada51-9c10-4f38-b1d7-741932bce68c", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "4ca27aec-6670-420a-891e-1a3471ab953c", "call": "AudioPlayer.Play" },
        { "on": "Experiment.GoesBack", "to": "218ada51-9c10-4f38-b1d7-741932bce68c", "call": "{{Namespace}}.Traces.TakeAway" },
        { "on": "Experiment.Started", "to": "764a6aac-e075-47bf-bc58-293faeca66d4", "call": "{{Namespace}}.Traces.TakeAway" },
        { "on": "Experiment.Started", "to": "764a6aac-e075-47bf-bc58-293faeca66d4", "call": "{{Namespace}}.Kick.Give" },
        { "on": "Experiment.Started", "to": "78dcbe0d-3d36-4756-8f50-e08396805f36", "call": "AudioPlayer.Play" },
        { "on": "Experiment.GoesBack", "to": "764a6aac-e075-47bf-bc58-293faeca66d4", "call": "{{Namespace}}.Traces.TakeAway" }
      ]
    },
    {
      "uuid": "d472a4f0-64f7-4af5-b31f-feedbb3db8ff",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "6e004b29-6e7e-4f2b-8760-1d16a4fd945f",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Fast balls.png}}", "size": { "x": 3.46154, "y": 3.46154, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "4ca27aec-6670-420a-891e-1a3471ab953c",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Cannon without",
      "Transform3D": { "position": { "x": -2.45, "y": 0, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cannon.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Rubber", "material": "{{Asset:Assets/Materials/Rubber.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 0.4, "y": 0.2, "z": 0.25 }, "offset": { "x": 0, "y": 0.1, "z": 0 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Cannon.wav}}", "volume_db": -7 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "e407953d-c227-4435-a999-9f1c54d26489",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Board without",
      "Transform3D": { "position": { "x": -0.02, "y": 0, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Thin wall.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 0.02, "y": 0.43, "z": 0.48 }, "offset": { "x": 0, "y": 0.48, "z": 0 }, "bounce": 0.05 }
    },
    {
      "uuid": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Catcher without",
      "Transform3D": { "position": { "x": 1.98, "y": 0, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Catcher.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Rubber", "material": "{{Asset:Assets/Materials/Rubber.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "Area3D": {},
      "Collider3D": { "extents": { "x": 0.85, "y": 0.4, "z": 0.44 }, "offset": { "x": -0.02, "y": 0.42, "z": 0 }, "sensor": true },
      "scripts": [ { "type": "{{Namespace}}.Field", "Drag": 38 } ]
    },
    {
      "uuid": "12ea4854-fae3-47a1-a6d7-d25027271635",
      "parent": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "name": "Floor",
      "Transform3D": { "position": { "x": 0, "y": 0.03, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.75, "y": 0.025, "z": 0.45 } }
    },
    {
      "uuid": "6dc963b5-4713-44a4-b0e2-48ef2dcdd582",
      "parent": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "name": "Behind",
      "Transform3D": { "position": { "x": 0, "y": 0.31, "z": -0.45 } },
      "Collider3D": { "extents": { "x": 0.78, "y": 0.31, "z": 0.035 } }
    },
    {
      "uuid": "a88614b2-f493-4396-897b-7ee4b4568663",
      "parent": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "name": "Entry",
      "Transform3D": { "position": { "x": -0.75, "y": 0.1, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.1, "z": 0.45 } }
    },
    {
      "uuid": "c4bd52f1-5667-49b7-b092-b6eff31779cf",
      "parent": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "name": "In front",
      "Transform3D": { "position": { "x": 0, "y": 0.31, "z": 0.45 } },
      "Collider3D": { "extents": { "x": 0.78, "y": 0.31, "z": 0.035 } }
    },
    {
      "uuid": "94ec5964-a387-4113-a5a9-3375a371a625",
      "parent": "a15fce6e-9e7d-4d3e-8072-9245e34f0ab3",
      "name": "End",
      "Transform3D": { "position": { "x": 0.75, "y": 0.31, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.31, "z": 0.45 } }
    },
    {
      "uuid": "218ada51-9c10-4f38-b1d7-741932bce68c",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Ball without",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -2.35, "y": 0.4, "z": 0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0.1, "angular_damp": 2 },
      "scripts": [
        { "type": "{{Namespace}}.Kick", "Speed": [40, 0.2, 0] },
        { "type": "{{Namespace}}.Traces", "Marks": "cd66dba5-2115-4d10-beb7-39bc15e120da" }
      ]
    },
    {
      "uuid": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Marks without",
      "Transform3D": {}
    },
    {
      "uuid": "47a3d390-dfaa-4fce-963f-4e38776af9d5",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 1",
      "Transform3D": { "position": { "x": -1.683, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "c8dbfe76-32e1-49b9-81b4-aa207327acb9",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 2",
      "Transform3D": { "position": { "x": -1.016, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "b2e3df55-d9f5-4888-acae-f9a0e52ae227",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 3",
      "Transform3D": { "position": { "x": -0.349, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "aa945ece-113d-4412-9021-20fb030a5553",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 4",
      "Transform3D": { "position": { "x": 0.318, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "6a8571bd-54e2-43a6-9dd8-d777f3b71634",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 5",
      "Transform3D": { "position": { "x": 0.985, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "f8a96490-5ca0-47f3-aeda-fa2e6b3fc0c2",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 6",
      "Transform3D": { "position": { "x": 1.652, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "94581c81-40be-4a64-8e56-587fb607fbb8",
      "parent": "cd66dba5-2115-4d10-beb7-39bc15e120da",
      "name": "Mark 7",
      "Transform3D": { "position": { "x": 2.319, "y": 0.4, "z": 0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "78dcbe0d-3d36-4756-8f50-e08396805f36",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Cannon with",
      "Transform3D": { "position": { "x": -2.45, "y": 0, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cannon.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Rubber", "material": "{{Asset:Assets/Materials/Rubber.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 0.4, "y": 0.2, "z": 0.25 }, "offset": { "x": 0, "y": 0.1, "z": 0 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Cannon.wav}}", "volume_db": -7 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "a4e3d9c9-680f-4e4a-be7f-e24ac1473ec8",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Board with",
      "Transform3D": { "position": { "x": -0.02, "y": 0, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Thin wall.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 0.02, "y": 0.43, "z": 0.48 }, "offset": { "x": 0, "y": 0.48, "z": 0 }, "bounce": 0.05 }
    },
    {
      "uuid": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Catcher with",
      "Transform3D": { "position": { "x": 1.98, "y": 0, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Catcher.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Rubber", "material": "{{Asset:Assets/Materials/Rubber.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "Area3D": {},
      "Collider3D": { "extents": { "x": 0.85, "y": 0.4, "z": 0.44 }, "offset": { "x": -0.02, "y": 0.42, "z": 0 }, "sensor": true },
      "scripts": [ { "type": "{{Namespace}}.Field", "Drag": 38 } ]
    },
    {
      "uuid": "6ad1e928-983b-456d-8a38-740f61a6de60",
      "parent": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "name": "Floor",
      "Transform3D": { "position": { "x": 0, "y": 0.03, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.75, "y": 0.025, "z": 0.45 } }
    },
    {
      "uuid": "10b7cccf-36c1-400d-a30e-72f8ec4c6cd7",
      "parent": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "name": "Behind",
      "Transform3D": { "position": { "x": 0, "y": 0.31, "z": -0.45 } },
      "Collider3D": { "extents": { "x": 0.78, "y": 0.31, "z": 0.035 } }
    },
    {
      "uuid": "ac618987-cb94-490f-b1af-bee12bbc6352",
      "parent": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "name": "Entry",
      "Transform3D": { "position": { "x": -0.75, "y": 0.1, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.1, "z": 0.45 } }
    },
    {
      "uuid": "82975f0c-61d0-4b1a-9f46-fffd46696679",
      "parent": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "name": "In front",
      "Transform3D": { "position": { "x": 0, "y": 0.31, "z": 0.45 } },
      "Collider3D": { "extents": { "x": 0.78, "y": 0.31, "z": 0.035 } }
    },
    {
      "uuid": "0f39ffb2-1455-4cb6-8e19-b1f9f6079309",
      "parent": "3db5e70d-978c-4d95-86bc-ade2cc34ce39",
      "name": "End",
      "Transform3D": { "position": { "x": 0.75, "y": 0.31, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.31, "z": 0.45 } }
    },
    {
      "uuid": "764a6aac-e075-47bf-bc58-293faeca66d4",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Ball with",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -2.35, "y": 0.4, "z": -1.05 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0.1, "angular_damp": 2 },
      "scripts": [
        { "type": "{{Namespace}}.Kick", "Speed": [40, 0.2, 0] },
        { "type": "{{Namespace}}.Traces", "Marks": "7810d21e-a676-44ea-8f53-d38a4ff5bf64" },
        { "type": "{{Namespace}}.LooksAhead" }
      ]
    },
    {
      "uuid": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Marks with",
      "Transform3D": {}
    },
    {
      "uuid": "61e72ec3-ce30-4f74-82c4-52e709ff74be",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 1",
      "Transform3D": { "position": { "x": -1.683, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "9befaaff-a076-4a62-989a-4bfc442868f9",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 2",
      "Transform3D": { "position": { "x": -1.016, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "8d46c52f-4446-464f-97be-aa74d2fb167d",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 3",
      "Transform3D": { "position": { "x": -0.349, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "e610d48d-4bbe-4cbe-bfd3-9907047380c7",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 4",
      "Transform3D": { "position": { "x": 0.318, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "93ec98cb-c770-4f6c-ba1e-9346f28048df",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 5",
      "Transform3D": { "position": { "x": 0.985, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "b5122232-9cfc-4a5d-8066-431ff4933d67",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 6",
      "Transform3D": { "position": { "x": 1.652, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "b504f686-64f4-4658-aeb7-7c18912c24b0",
      "parent": "7810d21e-a676-44ea-8f53-d38a4ff5bf64",
      "name": "Mark 7",
      "Transform3D": { "position": { "x": 2.319, "y": 0.4, "z": -1.05 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Ghost.mat3d}}" }
    },
    {
      "uuid": "5298f62c-c5a7-4b7f-adfc-fec71eea9564",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "Without",
      "Transform3D": { "position": { "x": -1.15, "y": 0, "z": 1.5 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Without.png}}", "size": { "x": 1.88103, "y": 1.88103, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "7270707d-3a85-45aa-83a4-20377c76c933",
      "parent": "7101e704-994c-44be-bdd6-2de5f927ff48",
      "name": "With",
      "Transform3D": { "position": { "x": -1.15, "y": 0, "z": -0.4 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/With.png}}", "size": { "x": 1.02308, "y": 1.02308, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    }
  ]
}
