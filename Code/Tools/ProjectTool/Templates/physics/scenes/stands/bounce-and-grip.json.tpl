{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce and grip",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Bounce and grip", "About": "The same balls, but each bounces more than the one before it. The same blocks, but each has more grip.", "Source": "Bounce and Friction are said by each Collider3D: choose a ball or a block in scenes/stands/bounce-and-grip.json.", "Distance": 7.2, "Middle": 0.12 },
        { "type": "{{Namespace}}.Experiment", "Does": "Let all of them go" }
      ],
      "connections": [
        { "on": "Experiment.Started", "to": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323", "call": "{{Namespace}}.LetsGo.LetGo" },
        { "on": "Experiment.Started", "to": "2256f797-1f24-4326-a26f-69e082abb2d3", "call": "{{Namespace}}.LetsGo.LetGo" }
      ]
    },
    {
      "uuid": "245b0721-4fbb-47af-ba69-d88b8b882792",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "238301c7-49f1-4f45-bade-30f5aa7a46c1",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Bounce and grip.png}}", "size": { "x": 4.57846, "y": 4.57846, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "41bd32eb-40f9-4930-ac3c-02e0960ebb37",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Height board",
      "Transform3D": { "position": { "x": -1.58, "y": 0, "z": -1.25 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Height board.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 1.4, "y": 1.25, "z": 0.03 }, "offset": { "x": 0, "y": 1.29, "z": 0 } }
    },
    {
      "uuid": "222871f0-55ff-4086-a55a-967eee22b8d5",
      "parent": "41bd32eb-40f9-4930-ac3c-02e0960ebb37",
      "name": "Bar",
      "Transform3D": { "position": { "x": 0, "y": 2.42, "z": 0.28 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bar.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 1.4, "y": 0.045, "z": 0.25 } }
    },
    {
      "uuid": "5b6767d3-6508-413f-b2bd-5c05a44dd973",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Landing",
      "Transform3D": { "position": { "x": -1.58, "y": 0, "z": -0.85 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Landing.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 1.4, "y": 0.04, "z": 0.35 }, "offset": { "x": 0, "y": 0.04, "z": 0 }, "friction": 1 }
    },
    {
      "uuid": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Balls",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.LetsGo" } ]
    },
    {
      "uuid": "bf33b044-21d9-4696-b8c6-099bbe3a54fc",
      "parent": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "name": "Bounces 0",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -2.68, "y": 2.214, "z": -0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 1 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "bounce": 0, "density": 300 }
    },
    {
      "uuid": "55a68a4c-cfb0-4302-8c33-f645abd77181",
      "parent": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "name": "Bounces 0.3",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -2.13, "y": 2.214, "z": -0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 1 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "bounce": 0.3, "density": 300 }
    },
    {
      "uuid": "e26735fb-8a75-475d-ae72-642b6e0d78c8",
      "parent": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "name": "Bounces 0.6",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.58, "y": 2.214, "z": -0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Light green.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 1 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "bounce": 0.6, "density": 300 }
    },
    {
      "uuid": "244a63dc-7ad1-4a37-9128-8805993cdef0",
      "parent": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "name": "Bounces 0.8",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -1.03, "y": 2.214, "z": -0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 1 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "bounce": 0.8, "density": 300 }
    },
    {
      "uuid": "dd86da3a-bf26-456a-b185-3c3f1ed47438",
      "parent": "8fbeb24a-a87f-4cfe-ab83-0cbfffc41323",
      "name": "Bounces 0.9",
      "instance": "{{Asset:scenes/ball.json}}",
      "Transform3D": { "position": { "x": -0.48, "y": 2.214, "z": -0.85 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic", "linear_damp": 0, "angular_damp": 1 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "bounce": 0.9, "density": 300 }
    },
    {
      "uuid": "94963da1-0a02-461e-b065-f39b2b083423",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce 0",
      "Transform3D": { "position": { "x": -2.68, "y": 0, "z": -0.28 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.png}}", "size": { "x": 0.20821, "y": 0.20821, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "88aa7382-0d75-4e61-9467-6d0828850930",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce 0.3",
      "Transform3D": { "position": { "x": -2.13, "y": 0, "z": -0.28 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.3.png}}", "size": { "x": 0.41889, "y": 0.41889, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "ba3abf02-372e-41d9-91e6-469cfb6329fe",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce 0.6",
      "Transform3D": { "position": { "x": -1.58, "y": 0, "z": -0.28 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.6.png}}", "size": { "x": 0.42385, "y": 0.42385, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "25e30d52-ff0c-4e38-9be2-043e56f55c64",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce 0.8",
      "Transform3D": { "position": { "x": -1.03, "y": 0, "z": -0.28 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.8.png}}", "size": { "x": 0.42632, "y": 0.42632, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "4491b7de-4612-441d-a161-e5eebc74488f",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Bounce 0.9",
      "Transform3D": { "position": { "x": -0.48, "y": 0, "z": -0.28 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.9.png}}", "size": { "x": 0.42385, "y": 0.42385, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Slide",
      "Transform3D": { "position": { "x": 1.55, "y": 0, "z": -0.55 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Slide.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] }
    },
    {
      "uuid": "19a08214-56dd-4479-8f42-a86ce6c239df",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Slope",
      "Transform3D": { "position": { "x": 0, "y": 0.56256, "z": -0.01409 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 1.25, "y": 0.04, "z": 1.45 }, "friction": 1 }
    },
    {
      "uuid": "9f95ddb2-d785-4508-a491-bb83ebd614dc",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Rail 1",
      "Transform3D": { "position": { "x": -1.225, "y": 0.62808, "z": 0.01057 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 0.06, "z": 1.45 }, "friction": 0 }
    },
    {
      "uuid": "4a009c05-1447-4034-b404-0f6e66d59c59",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Rail 2",
      "Transform3D": { "position": { "x": -0.6125, "y": 0.62808, "z": 0.01057 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 0.06, "z": 1.45 }, "friction": 0 }
    },
    {
      "uuid": "f54cdcb7-14e5-4a04-a9b4-1adafd1f9e88",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Rail 3",
      "Transform3D": { "position": { "x": 0, "y": 0.62808, "z": 0.01057 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 0.06, "z": 1.45 }, "friction": 0 }
    },
    {
      "uuid": "cc0f450b-2771-4ef5-9cc5-c5179930dd09",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Rail 4",
      "Transform3D": { "position": { "x": 0.6125, "y": 0.62808, "z": 0.01057 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 0.06, "z": 1.45 }, "friction": 0 }
    },
    {
      "uuid": "7522937a-1e86-40f9-b309-806a36e02229",
      "parent": "63cb66c7-3fec-4115-86b8-1c57ba56ff9e",
      "name": "Rail 5",
      "Transform3D": { "position": { "x": 1.225, "y": 0.62808, "z": 0.01057 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 0.06, "z": 1.45 }, "friction": 0 }
    },
    {
      "uuid": "2256f797-1f24-4326-a26f-69e082abb2d3",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Blocks",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.LetsGo" } ]
    },
    {
      "uuid": "e3f032fc-46b7-454f-9ac0-b32a64d64782",
      "parent": "2256f797-1f24-4326-a26f-69e082abb2d3",
      "name": "Grip 0.05",
      "instance": "{{Asset:scenes/block.json}}",
      "Transform3D": { "position": { "x": 0.63125, "y": 1.11715, "z": -1.55206 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.13, "z": 0.23 }, "friction": 0.05, "density": 300 }
    },
    {
      "uuid": "f2fe3ee7-00ff-4890-b66f-e52effa1ceef",
      "parent": "2256f797-1f24-4326-a26f-69e082abb2d3",
      "name": "Grip 0.2",
      "instance": "{{Asset:scenes/block.json}}",
      "Transform3D": { "position": { "x": 1.24375, "y": 1.11715, "z": -1.55206 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.13, "z": 0.23 }, "friction": 0.2, "density": 300 }
    },
    {
      "uuid": "d31b81ba-36d6-4e2b-8ebe-57fe9cb6115c",
      "parent": "2256f797-1f24-4326-a26f-69e082abb2d3",
      "name": "Grip 0.5",
      "instance": "{{Asset:scenes/block.json}}",
      "Transform3D": { "position": { "x": 1.85625, "y": 1.11715, "z": -1.55206 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.13, "z": 0.23 }, "friction": 0.5, "density": 300 }
    },
    {
      "uuid": "c3d99895-c215-4e53-bc7a-a04b818b1a06",
      "parent": "2256f797-1f24-4326-a26f-69e082abb2d3",
      "name": "Grip 0.9",
      "instance": "{{Asset:scenes/block.json}}",
      "Transform3D": { "position": { "x": 2.46875, "y": 1.11715, "z": -1.55206 }, "rotation": { "x": 0.17903, "y": 0, "z": 0, "w": 0.98384 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.13, "z": 0.23 }, "friction": 0.9, "density": 300 }
    },
    {
      "uuid": "599e4fca-8e14-4992-9e0f-bdac3fd17dd1",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Buffer",
      "Transform3D": { "position": { "x": 1.55, "y": 0.09, "z": 1.32 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Buffer.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "Collider3D": { "extents": { "x": 1.3, "y": 0.09, "z": 0.07 } }
    },
    {
      "uuid": "12e45792-ccf0-4de5-a3ee-344ebc3e694f",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Grip 0.05",
      "Transform3D": { "position": { "x": 0.63125, "y": 0, "z": 1.6 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.05.png}}", "size": { "x": 0.59239, "y": 0.59239, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "efa32c74-910a-473b-ab4e-6b2503dd3348",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Grip 0.2",
      "Transform3D": { "position": { "x": 1.24375, "y": 0, "z": 1.6 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.2.png}}", "size": { "x": 0.42632, "y": 0.42632, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "c7c2adb2-d9c6-4af1-836d-0ff62f12c420",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Grip 0.5",
      "Transform3D": { "position": { "x": 1.85625, "y": 0, "z": 1.6 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.5.png}}", "size": { "x": 0.42137, "y": 0.42137, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "8d832f3f-5075-4c92-8596-e7d8bd9c43c5",
      "parent": "86f6c3a4-891f-408e-bc2d-2b9244b6e1e9",
      "name": "Grip 0.9",
      "Transform3D": { "position": { "x": 2.46875, "y": 0, "z": 1.6 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/0.9.png}}", "size": { "x": 0.42385, "y": 0.42385, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    }
  ]
}
