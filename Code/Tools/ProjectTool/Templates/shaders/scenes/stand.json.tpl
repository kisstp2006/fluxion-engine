{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "3aeb5665-d0e9-455c-b0a8-5f96e300bac4",
      "name": "Stand",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand" } ]
    },
    {
      "uuid": "b2668618-c7d2-4835-a351-c88445492229",
      "parent": "3aeb5665-d0e9-455c-b0a8-5f96e300bac4",
      "name": "Plinth",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Hall/Plinth.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } ] }
    },
    {
      "uuid": "bc8757ba-11ad-4d03-aa8f-b728bd8431ce",
      "parent": "3aeb5665-d0e9-455c-b0a8-5f96e300bac4",
      "name": "Plate",
      "Transform3D": { "position": { "x": 0, "y": -0.2, "z": 1 }, "rotation": { "x": -0.43837, "y": 0, "z": 0, "w": 0.89879 } },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.24, "y": 0.2, "z": 0.02 } },
      "Material3D": { "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }
    },
    {
      "uuid": "fa30629c-ee4c-423b-ad70-3a868c39861d",
      "parent": "bc8757ba-11ad-4d03-aa8f-b728bd8431ce",
      "name": "Plaque",
      "Label3D": { "text": "Name", "size": 64, "pixel_size": 0.0024, "color": { "r": 0.95, "g": 0.9, "b": 0.8, "a": 1 } },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.013 } }
    },
    {
      "uuid": "1652cfea-186a-4b9d-be19-1ed5d10a5f2f",
      "parent": "3aeb5665-d0e9-455c-b0a8-5f96e300bac4",
      "name": "Lamp",
      "SpotLight3D": { "color": { "r": 1, "g": 0.94, "b": 0.86, "a": 1 }, "intensity": 26000, "range": 4.6, "radius": 0.05, "angle": 0.36, "blend": 0.8 },
      "Shadow3D": { "contact_length": 0 },
      "Transform3D": { "position": { "x": 0.75, "y": 3.2, "z": 1.5 }, "rotation": { "x": -0.47985, "y": 0.19989, "z": 0.11328, "w": 0.84674 } },
      "scripts": [ { "type": "{{Namespace}}.ShadowWhileSeen" } ]
    }
  ]
}
