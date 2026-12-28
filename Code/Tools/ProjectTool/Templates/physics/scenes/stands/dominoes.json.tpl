{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Dominoes",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Dominoes", "About": "Each falls against the next: round the bend, up the stair, and against the bell.", "Source": "scenes/stands/dominoes.json: the first one's Kick says how hard it is pushed. Take one out, and look what happens.", "Distance": 6.8, "Middle": 0.12 },
        { "type": "{{Namespace}}.Experiment", "Does": "Push the first", "OnlyOnce": true }
      ],
      "connections": [ { "on": "Experiment.Started", "to": "3b30d45c-80bd-4075-b1f1-46179274e07c", "call": "{{Namespace}}.Kick.Give" } ]
    },
    {
      "uuid": "b563328f-c067-4f4e-9e2e-87882e0880e4",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "5917946b-f5b9-4350-baab-abeed5b763e5",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Dominoes.png}}", "size": { "x": 2.99487, "y": 2.99487, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Stair",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Domino stair.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" } ] }
    },
    {
      "uuid": "2ea9f67d-45cd-43b0-9d81-cbdd0851db91",
      "parent": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "name": "Step 1",
      "Transform3D": { "position": { "x": 0.22, "y": 0.045, "z": -1.1 } },
      "Collider3D": { "extents": { "x": 0.26, "y": 0.045, "z": 0.31 } }
    },
    {
      "uuid": "c1de32b7-5474-4942-9865-4e99265a9330",
      "parent": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "name": "Step 2",
      "Transform3D": { "position": { "x": -0.3, "y": 0.09, "z": -1.1 } },
      "Collider3D": { "extents": { "x": 0.26, "y": 0.09, "z": 0.31 } }
    },
    {
      "uuid": "4722fd88-e296-4610-a7f7-7adc1add9415",
      "parent": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "name": "Step 3",
      "Transform3D": { "position": { "x": -0.82, "y": 0.135, "z": -1.1 } },
      "Collider3D": { "extents": { "x": 0.26, "y": 0.135, "z": 0.31 } }
    },
    {
      "uuid": "0315898c-7445-4ed5-b9b8-9bd2e1dffca2",
      "parent": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "name": "Step 4",
      "Transform3D": { "position": { "x": -1.555, "y": 0.18, "z": -1.1 } },
      "Collider3D": { "extents": { "x": 0.475, "y": 0.18, "z": 0.31 } }
    },
    {
      "uuid": "e4ee08a5-29d1-405a-a942-3873d8f2cdca",
      "parent": "a2b75f32-a314-4574-a60f-099ca5a502ca",
      "name": "Beam",
      "Transform3D": { "position": { "x": -2.32, "y": 1.26, "z": -1.1 } },
      "RigidBody3D": { "type": "static" },
      "Collider3D": { "extents": { "x": 0.04, "y": 0.04, "z": 0.5 } }
    },
    {
      "uuid": "c96ad543-73c9-4600-84a5-b239d0d83c63",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Bell",
      "Transform3D": { "position": { "x": -2.32, "y": 0.82, "z": -1.1 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bell.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Brass.mat3d}}" }, { "surface": "Ink", "material": "{{Asset:Assets/Materials/Ink.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 1.2 },
      "Collider3D": { "shape": "cylinder", "radius": 0.17, "height": 0.3, "density": 300 },
      "Joint3D": { "kind": "ball", "connected": "e4ee08a5-29d1-405a-a942-3873d8f2cdca", "position": { "x": 0, "y": 0.44, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Knocks", "Quietest": 0.05, "Loudest": 0.6, "QuieterBy": 8 } ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Bell.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "3b30d45c-80bd-4075-b1f1-46179274e07c",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 1",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -2.34, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Kick", "Speed": [0.7, 0, 0], "Turn": [0, 0, -2.6] } ]
    },
    {
      "uuid": "f4984438-2261-4c8a-9c9f-44a65adc7778",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 2",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -2.08255, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "986b13a8-b6c1-45ae-9252-091eec1d12d5",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 3",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.82509, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "2c98cdcd-81f2-4355-912e-dbcf35a6bafa",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 4",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.56764, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "03ed024e-d225-4de5-af58-24b061352c47",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 5",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.31019, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "01b54c69-88e1-421f-ae46-66abbad329fb",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 6",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.05274, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "0bfbc70a-758e-4207-92f0-39bff6862cab",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 7",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.79528, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "46571444-93a3-4b2f-933a-236a9c9804a0",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 8",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.53783, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "64ac0f54-ac04-41cc-bd4c-2c692c9df713",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 9",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.28038, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "c33474fc-b824-43a2-a48b-7e47ee74557e",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 10",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.02293, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "958bd0ea-463d-4ff2-9d7c-b5f36f30158c",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 11",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.23453, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "02105d77-54b0-46f1-aecc-35ad941afa6f",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 12",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.49198, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "ea7c316c-9051-42e5-93ad-342cec906708",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 13",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.74943, "y": 0.25, "z": 1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "bb0ec6d9-66ce-47c4-ae2d-653d593f036e",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 14",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.00689, "y": 0.25, "z": 1.09998 }, "rotation": { "x": 0, "y": 0.70932, "z": 0, "w": 0.70489 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "8e5412ec-219c-46d4-b2d1-2f63d7043ad1",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 15",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.2618, "y": 0.25, "z": 1.06839 }, "rotation": { "x": 0, "y": 0.78677, "z": 0, "w": 0.61725 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "0c76dbbb-9649-4b3c-abe9-622592a837b6",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 16",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.50244, "y": 0.25, "z": 0.97855 }, "rotation": { "x": 0, "y": 0.85345, "z": 0, "w": 0.52117 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "865511e1-daf0-4cc2-bee7-54791625a2d9",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 17",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.71568, "y": 0.25, "z": 0.83534 }, "rotation": { "x": 0, "y": 0.90847, "z": 0, "w": 0.41796 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "fb787b7d-36a3-412b-8159-9c93fb995cab",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 18",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.8899, "y": 0.25, "z": 0.64659 }, "rotation": { "x": 0, "y": 0.95105, "z": 0, "w": 0.30903 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "c260e82b-d42b-4a17-a848-2a152f544c43",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 19",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 2.01559, "y": 0.25, "z": 0.42257 }, "rotation": { "x": 0, "y": 0.98063, "z": 0, "w": 0.19587 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "ee86d68c-49a2-4628-9e87-c2cf52cf6810",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 20",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 2.08591, "y": 0.25, "z": 0.17552 }, "rotation": { "x": 0, "y": 0.99679, "z": 0, "w": 0.08004 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "1f41c826-db9b-4dfb-8454-fccf8fda6859",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 21",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 2.09701, "y": 0.25, "z": -0.08111 }, "rotation": { "x": 0, "y": 0.99932, "z": 0, "w": -0.03689 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "91b4dd94-6e88-4139-8cd7-b0127f14ef1d",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 22",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 2.04829, "y": 0.25, "z": -0.33331 }, "rotation": { "x": 0, "y": 0.98818, "z": 0, "w": -0.15332 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "9131970f-727d-47ca-b2bf-8945af1f79f2",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 23",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.94241, "y": 0.25, "z": -0.56734 }, "rotation": { "x": 0, "y": 0.96352, "z": 0, "w": -0.26764 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "7db66c36-9d60-4fa0-b9e3-cac7f02e965c",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 24",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.78514, "y": 0.25, "z": -0.77043 }, "rotation": { "x": 0, "y": 0.92568, "z": 0, "w": -0.37831 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "9fce8216-5590-4eae-ac66-611e299fcb22",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 25",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.58506, "y": 0.25, "z": -0.93151 }, "rotation": { "x": 0, "y": 0.87518, "z": 0, "w": -0.4838 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "9bef1eb7-d346-4990-bf88-1dfbc5f4c428",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 26",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.35307, "y": 0.25, "z": -1.0418 }, "rotation": { "x": 0, "y": 0.8127, "z": 0, "w": -0.58268 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "7ed85932-7983-48f8-a9cb-9ad6a916636d",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 27",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 1.10183, "y": 0.25, "z": -1.09528 }, "rotation": { "x": 0, "y": 0.73911, "z": 0, "w": -0.67358 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "4c48eb7d-cd7e-4ccf-bfed-1c0b09200ea7",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 28",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.84453, "y": 0.25, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "f584e903-823d-4689-bff4-d80b6ca5bf45",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 29",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.58707, "y": 0.25, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "66fd3d7c-b61c-48e4-86aa-297ec50dbc6b",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 30",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.32962, "y": 0.34, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "193f478e-79fb-4994-9bbd-d0aa65d1e0da",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 31",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": 0.07217, "y": 0.34, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "0fa5a431-e328-4471-ad28-d738597923ee",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 32",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.18528, "y": 0.43, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" } ] }
    },
    {
      "uuid": "8eb6ba7d-b9f0-490b-b36b-e4ac94a7f992",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 33",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.44274, "y": 0.43, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "0d3c186e-4e6d-4df5-b145-bbaa4b41c04d",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 34",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.70019, "y": 0.52, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "c6af812f-f7d5-4d1b-b279-88795f43a982",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 35",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -0.95764, "y": 0.52, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "f63518af-8de7-4160-bc35-675e03b52f84",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 36",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.21509, "y": 0.61, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] }
    },
    {
      "uuid": "814dba91-fa4c-4174-8faf-b542343d3b99",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 37",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.47255, "y": 0.61, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    },
    {
      "uuid": "1b408f44-4a90-4adb-97d1-9e500d8e7692",
      "parent": "8e767203-3a7b-411b-bfd4-8c37bce0f9e1",
      "name": "Domino 38",
      "instance": "{{Asset:scenes/domino.json}}",
      "Transform3D": { "position": { "x": -1.73, "y": 0.61, "z": -1.1 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": -0.70711 }, "interpolate": true },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] }
    }
  ]
}
