{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Window",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "A window is a lamp", "About": "Light from a whole pane goes round things: it has no hard shadow, and it shines on glaze as a window does", "Source": "scenes/window.json: Width, Height and Intensity of the area light" }, { "type": "{{Namespace}}.Comparison", "With": [ "22bd7fb3-d1d8-470d-a1cd-05ccdb2f1b73" ], "Without": [ "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef" ], "SaidWith": "A pane of 1.3 by 1.5 m, 2200 lm", "SaidWithout": "A bulb of 3 cm in the same place, 2200 lm" } ]
    },
    {
      "uuid": "af5b8bb5-cda7-4e96-9c81-9012b1982699",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "b8813a7b-cd07-5a26-aa57-e51e9982c1d3", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Slate.mat3d}}" } },
        { "uuid": "cb5183fa-7a7f-5635-b111-0c12c23d1ec0", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Slate.mat3d}}" } },
        { "uuid": "501720f0-7b40-5503-80e1-7901c95318bb", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Slate.mat3d}}" } }
      ]
    },
    {
      "uuid": "994a967a-4644-4bce-b73a-2b8b4c844d21",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 0.3, "y": 0, "z": -0.45 } }
    },
    {
      "uuid": "d38074ff-22fe-4eda-884f-bf0f91069b71",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Linen",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Runner.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Linen.mat3d}}" },
      "Transform3D": { "position": { "x": 0.62, "y": 0, "z": -0.45 } }
    },
    {
      "uuid": "9472894b-9f43-4e6d-81f1-a439cf54eebd",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Jug",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Jug.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Glaze.mat3d}}" },
      "Transform3D": { "position": { "x": -0.05, "y": 0.765, "z": -0.5 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 } }
    },
    {
      "uuid": "62e06840-e435-4688-a946-bafe4583f6f9",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Bowl of fruit",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bowl of fruit.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Apple", "material": "{{Asset:Assets/Materials/Stuff/Apple.mat3d}}" }, { "surface": "Stalk", "material": "{{Asset:Assets/Materials/Stuff/Dark mane.mat3d}}" }, { "surface": "Pear", "material": "{{Asset:Assets/Materials/Stuff/Pear.mat3d}}" }, { "surface": "Lemon", "material": "{{Asset:Assets/Materials/Stuff/Lemon.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.32, "y": 0.775, "z": -0.42 }, "rotation": { "x": 0, "y": -0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "eec6f9e0-c29a-4faa-95f3-54131326f0f5",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Chair",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Chair.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 1.35, "y": 0, "z": 0.15 }, "rotation": { "x": 0, "y": -0.46175, "z": 0, "w": 0.88701 } }
    },
    {
      "uuid": "40aeb87b-5652-4c1a-b6ce-63e88cd398f5",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Picture",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Picture frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Picture", "material": "{{Asset:Assets/Materials/Pictures/Evening.mat3d}}" }, { "surface": "Frame", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.85, "y": 1.65, "z": -1.59 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "aee96890-eed6-43ce-966a-83402dbcb39f",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Frame of the window",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Window.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" },
      "Transform3D": { "position": { "x": -2.09, "y": 1.5, "z": -0.35 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "1aef4fdc-ac07-4b48-9ca9-62e8ba5bb616",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Curtain",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Curtain.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Curtain", "material": "{{Asset:Assets/Materials/Stuff/Curtain.mat3d}}" }, { "surface": "Rod", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.95, "y": 2.42, "z": -1.2 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "a91c41dc-b07a-4a47-984d-f9bfffb0ff60",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Other curtain",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Curtain.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Curtain", "material": "{{Asset:Assets/Materials/Stuff/Curtain.mat3d}}" }, { "surface": "Rod", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.95, "y": 2.42, "z": 0.5 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "22bd7fb3-d1d8-470d-a1cd-05ccdb2f1b73",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Evening outside",
      "Transform3D": {}
    },
    {
      "uuid": "4b0696a3-a92c-41b7-970b-da9e3349a1fe",
      "parent": "22bd7fb3-d1d8-470d-a1cd-05ccdb2f1b73",
      "name": "Sky",
      "MeshInstance3D": { "cast_shadow": false, "gi_mode": "off" },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 1.25, "y": 1, "z": 1.45 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Window sky.mat3d}}" },
      "Transform3D": { "position": { "x": -2.085, "y": 1.5, "z": -0.35 }, "rotation": { "x": 0.5, "y": 0.5, "z": -0.5, "w": 0.5 } }
    },
    {
      "uuid": "c88117a8-2aea-47b0-82f2-076cb15b6ece",
      "parent": "22bd7fb3-d1d8-470d-a1cd-05ccdb2f1b73",
      "name": "Light of the window",
      "AreaLight3D": { "color": { "r": 0.98, "g": 0.966, "b": 1, "a": 1 }, "intensity": 2200, "width": 1.3, "height": 1.5, "range": 4.6, "specular": 1 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -1.98, "y": 1.5, "z": -0.35 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef",
      "parent": "cc29fc9f-fcba-4e42-87b9-1fd586112f26",
      "name": "Bulb",
      "enabled": false,
      "Transform3D": {}
    },
    {
      "uuid": "c1827011-3369-4ce8-9b24-e516ba5c77e6",
      "parent": "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef",
      "name": "Night",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 1.25, "y": 1, "z": 1.45 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" },
      "Transform3D": { "position": { "x": -2.085, "y": 1.5, "z": -0.35 }, "rotation": { "x": 0.5, "y": 0.5, "z": -0.5, "w": 0.5 } }
    },
    {
      "uuid": "5b9f300e-0ad5-48bb-93a8-d16326dd2806",
      "parent": "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef",
      "name": "Glass",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.015 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bare bulb.mat3d}}" },
      "Transform3D": { "position": { "x": -1.8, "y": 1.5, "z": -0.35 } }
    },
    {
      "uuid": "f6c5fe55-71f2-45cd-9251-ebdcc6237675",
      "parent": "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef",
      "name": "Lamp",
      "PointLight3D": { "color": { "r": 1, "g": 0.682, "b": 0.403, "a": 1 }, "intensity": 2200, "range": 4.6, "radius": 0.015 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -1.8, "y": 1.5, "z": -0.35 } }
    },
    {
      "uuid": "a827dbb0-3c0d-49d2-8665-4d132817dca2",
      "parent": "f09faf81-47ee-4f8c-90ca-15ad7e6c6fef",
      "name": "Cord",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.004, "height": 1.08, "segments": 6 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" },
      "Transform3D": { "position": { "x": -1.8, "y": 2.06, "z": -0.35 } }
    }
  ]
}
