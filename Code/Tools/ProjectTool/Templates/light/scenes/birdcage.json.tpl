{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Birdcage",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "A lamp has a size", "About": "The larger what light comes from, the softer the edge of a shadow, and the more so the farther it falls", "Source": "scenes/birdcage.json: the Radius of the lamp in the globe" }, { "type": "{{Namespace}}.Comparison", "With": [ "391b00d8-cc52-430c-b648-e1a59a61adda" ], "Without": [ "82b8238f-691f-453a-b3aa-76e93629986a" ], "SaidWith": "A globe of 14 cm, 800 lm", "SaidWithout": "A bare filament of 2 mm, and still 800 lm" } ]
    },
    {
      "uuid": "b9a7f0a6-6193-4611-92b2-23937a643e03",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "2bee499f-05d6-5012-be79-448c76df4841", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Apricot.mat3d}}" } },
        { "uuid": "9a8c5642-9ca8-5cc2-813b-f8bf7e3d35cd", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Apricot.mat3d}}" } },
        { "uuid": "0fd664fb-f44c-5ae8-8bc6-4c58da3a8244", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Apricot.mat3d}}" } }
      ]
    },
    {
      "uuid": "f4748539-69df-4795-adea-64a361d8c5b3",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Table of the cage",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Round table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": -0.35, "y": 0, "z": -0.5 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } }
    },
    {
      "uuid": "9d7042fb-e59a-400a-9d3d-e0f3d914045f",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Cage",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cage.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" }, { "surface": "Bird", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" }, { "surface": "Breast", "material": "{{Asset:Assets/Materials/Stuff/Light fur.mat3d}}" }, { "surface": "Wing", "material": "{{Asset:Assets/Materials/Paint/Orange.mat3d}}" }, { "surface": "Beak", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" }, { "surface": "Eye", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.35, "y": 0.65, "z": -0.5 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "bd39bae6-9f4b-4775-bac7-6ed366ee57e0",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Table of the lamp",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Round table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 0.62, "y": 0, "z": 0.55 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 } }
    },
    {
      "uuid": "14cff513-d229-488d-b407-a6fc5f879bf6",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Books",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Books.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Pages", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Red cover", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Blue cover", "material": "{{Asset:Assets/Materials/Paint/Blue.mat3d}}" }, { "surface": "Cream cover", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.62, "y": 0.62, "z": 0.55 }, "rotation": { "x": 0, "y": 0.21644, "z": 0, "w": 0.9763 } }
    },
    {
      "uuid": "b30b7e20-cf9e-45f9-8d72-91bc026a6a91",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Lamp foot",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lamp foot.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": 0.6, "y": 0.77, "z": 0.55 }, "scale": { "x": 0.85, "y": 0.85, "z": 0.85 } }
    },
    {
      "uuid": "998f84ff-09a4-411e-92e5-ee1983178531",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Picture",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Picture frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Picture", "material": "{{Asset:Assets/Materials/Pictures/Evening.mat3d}}" }, { "surface": "Frame", "material": "{{Asset:Assets/Materials/Paint/White.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.25, "y": 1.55, "z": -1.59 } }
    },
    {
      "uuid": "bd35f557-6972-49e9-bcee-3b25d71b170e",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Rug",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rug.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Pictures/Rug.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.012, "z": 0.1 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "391b00d8-cc52-430c-b648-e1a59a61adda",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Globe",
      "Transform3D": { "position": { "x": 0.6, "y": 0.97, "z": 0.55 } }
    },
    {
      "uuid": "a65b6674-9d96-4c76-ad19-7ff123e727c5",
      "parent": "391b00d8-cc52-430c-b648-e1a59a61adda",
      "name": "Opal glass",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.07 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Opal globe.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "fa6b954c-4ea5-4eb4-957c-b738202476a2",
      "parent": "391b00d8-cc52-430c-b648-e1a59a61adda",
      "name": "Lamp",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 800, "range": 4.6, "radius": 0.07 },
      "Shadow3D": {},
      "Transform3D": {}
    },
    {
      "uuid": "82b8238f-691f-453a-b3aa-76e93629986a",
      "parent": "d23e6b73-7721-436c-89b8-399e78fd4a48",
      "name": "Bare bulb",
      "enabled": false,
      "Transform3D": { "position": { "x": 0.6, "y": 0.97, "z": 0.55 } }
    },
    {
      "uuid": "144f034e-6de5-44bd-bd91-a2431a41f69c",
      "parent": "82b8238f-691f-453a-b3aa-76e93629986a",
      "name": "Filament",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.012 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bare bulb.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "19453527-92cd-4ed4-9ce8-9b1e3a0e77b6",
      "parent": "82b8238f-691f-453a-b3aa-76e93629986a",
      "name": "Lamp",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 800, "range": 4.6, "radius": 0.001 },
      "Shadow3D": {},
      "Transform3D": {}
    }
  ]
}
