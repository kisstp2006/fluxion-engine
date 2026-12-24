{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Crate",
      "Transform3D": { "interpolate": true },
      "RigidBody3D": { "angular_damp": 1.5 },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.2, "z": 0.2 }, "friction": 0.7, "density": 90 },
      "scripts": [
        { "type": "{{Namespace}}.Carriable", "Name": "the crate" },
        { "type": "{{Namespace}}.Knocks", "Sound": "06e69f4c-b3ad-4129-aafa-6052da79d859" }
      ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ]
    },
    {
      "uuid": "7cb28ecf-6283-4a6f-a93a-d755464df882",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Boards",
      "Transform3D": {},
      "Material3D": { "material": "{{Asset:Assets/Pine.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.36, "y": 0.36, "z": 0.36 } }
    },
    {
      "uuid": "51bf882c-e73e-4982-a069-6f43507ab79d",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Upper frame",
      "Transform3D": { "position": { "x": 0, "y": 0.18, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.4, "y": 0.04, "z": 0.4 } }
    },
    {
      "uuid": "8343ff23-4650-4740-a44a-6f54a1a5f679",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Lower frame",
      "Transform3D": { "position": { "x": 0, "y": -0.18, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.4, "y": 0.04, "z": 0.4 } }
    },
    {
      "uuid": "7315659c-88c9-4bf0-ad0f-c4aa614dc094",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Post 1",
      "Transform3D": { "position": { "x": -0.18, "y": 0, "z": -0.18 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.04, "y": 0.32, "z": 0.04 } }
    },
    {
      "uuid": "d8881131-63e2-46cb-ad32-e55b3bd91304",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Post 2",
      "Transform3D": { "position": { "x": -0.18, "y": 0, "z": 0.18 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.04, "y": 0.32, "z": 0.04 } }
    },
    {
      "uuid": "94c1c639-a4ab-4c8b-a11c-4608e2e22253",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Post 3",
      "Transform3D": { "position": { "x": 0.18, "y": 0, "z": -0.18 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.04, "y": 0.32, "z": 0.04 } }
    },
    {
      "uuid": "426ea57c-fe95-4d38-a5a1-3fe914596411",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Post 4",
      "Transform3D": { "position": { "x": 0.18, "y": 0, "z": 0.18 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.04, "y": 0.32, "z": 0.04 } }
    },
    {
      "uuid": "06e69f4c-b3ad-4129-aafa-6052da79d859",
      "parent": "98cae51b-7544-4e57-a40a-b346a8a9fa16",
      "name": "Knock",
      "Transform3D": {},
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/CrateLands.wav}}", "volume_db": -4 },
      "AudioSpatial3D": { "unit_size": 3 }
    }
  ]
}
