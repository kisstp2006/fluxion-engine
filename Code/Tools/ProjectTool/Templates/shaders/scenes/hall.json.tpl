{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Hall",
      "Transform3D": {}
    },
    {
      "uuid": "d933c32c-ab16-4675-9981-6176de50055c",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Floor",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 44, "y": 1, "z": 44 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Floor.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "c4abd59d-7064-458b-9eed-96a36b3d7227",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Back wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 21.6, "y": 10.5, "z": 0.3 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 5.25, "z": -7.75 } }
    },
    {
      "uuid": "2896f496-3dad-4aaf-b4a7-af2cb0d3a664",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Right wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 10.5, "z": 27.1 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": 10.65, "y": 5.25, "z": 5.95 } }
    },
    {
      "uuid": "015151f3-0f51-4069-b7fa-1c834f74f481",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Front wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 21.6, "y": 10.5, "z": 0.3 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 5.25, "z": 19.35 } }
    },
    {
      "uuid": "a3f7050a-d68a-4759-a4b6-c3476ec2bdaa",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Ceiling",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 21.6, "y": 0.2, "z": 27.4 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 10.6, "z": 5.8 } }
    },
    {
      "uuid": "4b926117-9de3-448d-8d48-63d59c8d9249",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Wall under the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 0.7, "z": 27.1 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": -10.65, "y": 0.35, "z": 5.95 } }
    },
    {
      "uuid": "3a4513cd-571b-4d19-84f7-8006e491932e",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Wall over the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 5.2, "z": 27.1 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": -10.65, "y": 7.9, "z": 5.95 } }
    },
    {
      "uuid": "ea125f39-1775-4249-ba2f-d6e7e2e1e089",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Wall behind the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 4.6, "z": 1.4 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": -10.65, "y": 3, "z": -6.9 } }
    },
    {
      "uuid": "34340941-3add-4aa5-954d-602c66990d36",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Wall before the window",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 4.6, "z": 13.7 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Wall.mat3d}}" },
      "Transform3D": { "position": { "x": -10.65, "y": 3, "z": 12.65 } }
    },
    {
      "uuid": "d57fdb21-7cf1-4709-bc66-356abfebbfc9",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 1",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 4.6, "z": 0.14 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": -6.2 } }
    },
    {
      "uuid": "47c31d10-5c48-405d-b77c-78454690a3ae",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 2",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.08, "y": 4.6, "z": 0.06 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": -4.2 } }
    },
    {
      "uuid": "006e47cb-49cf-4ed5-9fa5-fa13358ad911",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 3",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.08, "y": 4.6, "z": 0.06 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": -2.2 } }
    },
    {
      "uuid": "9c65f667-e9ac-4593-b385-19eb10d2691a",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 4",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 4.6, "z": 0.14 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": -0.2 } }
    },
    {
      "uuid": "7d3509b8-bf20-492d-bc75-9aa0721a3bb3",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 5",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.08, "y": 4.6, "z": 0.06 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": 1.8 } }
    },
    {
      "uuid": "c7ec699a-bcd5-41ac-a051-679815d6d3e6",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 6",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.08, "y": 4.6, "z": 0.06 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": 3.8 } }
    },
    {
      "uuid": "cd25913f-1f2b-4b5e-9d0e-26cf2bf8b279",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Bar 7",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 4.6, "z": 0.14 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3, "z": 5.8 } }
    },
    {
      "uuid": "791c704c-3940-4e75-a045-cd477a8c7798",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Light along the back wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 20.4, "y": 0.05, "z": 0.05 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Skirting.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.025, "z": -7.55 } }
    },
    {
      "uuid": "4a576403-d669-47e2-8d82-b3dedbe3dbb8",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Light along the right wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.05, "z": 26.6 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Skirting.mat3d}}" },
      "Transform3D": { "position": { "x": 10.45, "y": 0.025, "z": 5.8 } }
    },
    {
      "uuid": "8a4419f2-cda6-4fcd-96c5-4369036e077a",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Light along the left wall",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.05, "z": 26.6 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Skirting.mat3d}}" },
      "Transform3D": { "position": { "x": -10.45, "y": 0.025, "z": 5.8 } }
    },
    {
      "uuid": "4e101a59-91e5-4ed8-90d1-7caf9cc4d1bc",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Crossbar",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.08, "y": 0.06, "z": 12 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Bars.mat3d}}" },
      "Transform3D": { "position": { "x": -10.62, "y": 3.9, "z": -0.2 } }
    },
    {
      "uuid": "829dbabe-54b3-448e-9877-b7b46718237f",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Evening",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 17, "y": 1, "z": 7 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Dusk.mat3d}}" },
      "Transform3D": { "position": { "x": -11.6, "y": 3.4, "z": -0.2 }, "rotation": { "x": 0.5, "y": 0.5, "z": -0.5, "w": 0.5 } }
    },
    {
      "uuid": "91fd8e74-33a4-4f7e-9137-2acd82957e0d",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Light of the window",
      "AreaLight3D": { "color": { "r": 0.86, "g": 0.74, "b": 0.95, "a": 1 }, "intensity": 26000, "width": 12, "height": 4.6, "range": 26 },
      "Transform3D": { "position": { "x": -10.45, "y": 3, "z": -0.2 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "0367536f-b176-43ea-b6dc-56b9bcdaf08d",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Low sun",
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.58, "b": 0.28, "a": 1 }, "illuminance": 260, "angular_size": 0.02 },
      "Shadow3D": { "max_distance": 34, "cascades": 2 },
      "Transform3D": { "position": { "x": -14, "y": 7, "z": 3 }, "rotation": { "x": -0.128, "y": -0.77079, "z": -0.16384, "w": 0.60221 } }
    },
    {
      "uuid": "c73c91db-32d0-485d-ac1e-860a647205d9",
      "parent": "878e5241-d5d0-41a3-9a9e-6d0e1f25f546",
      "name": "Cool light from the right",
      "SpotLight3D": { "color": { "r": 0.58, "g": 0.7, "b": 1, "a": 1 }, "intensity": 330000, "range": 28, "radius": 0.5, "angle": 0.75, "blend": 1 },
      "Transform3D": { "position": { "x": 9.8, "y": 9, "z": 12 }, "rotation": { "x": -0.2512, "y": 0.24618, "z": 0.06623, "w": 0.93376 } }
    }
  ]
}
