{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Painted wall",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Pictures laid on", "About": "The wall, the floor and the pillar know nothing of the paint: each picture is laid on whatever is in its box", "Source": "scenes/painted-wall.json: the decals; move one, and it lies on what is there", "Middle": 0.95, "Climb": 0.14 }, { "type": "{{Namespace}}.Comparison", "With": [ "817de996-a9d7-4dee-a204-f929cb952ad5" ], "SaidWith": "Fourteen decals", "SaidWithout": "The room as it was built" } ]
    },
    {
      "uuid": "9e42af8b-7b4f-4a10-a92f-f7f6610fb7ea",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "9936a4a4-5193-54eb-ad8b-36f414d6f267", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Slab.mat3d}}" } }
      ]
    },
    {
      "uuid": "2994d557-41d5-4e37-be4a-f01cd1eef6e6",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Pillar",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.42, "y": 2.6, "z": 0.46 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Walls/White.mat3d}}" },
      "Transform3D": { "position": { "x": 1.35, "y": 1.3, "z": -1.38 } }
    },
    {
      "uuid": "35ba9c05-5a19-44e1-a8ec-d8eede4ccbd6",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Ladder",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ladder.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": -1.55, "y": 0, "z": -1.08 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "e4b3e2fb-d6ee-4b17-9fb0-9d4fecbe4b5f",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Paint pots",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Paint pots.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Tin", "material": "{{Asset:Assets/Materials/Stuff/Zinc.mat3d}}" }, { "surface": "Orange paint", "material": "{{Asset:Assets/Materials/Paint/Orange.mat3d}}" }, { "surface": "Blue paint", "material": "{{Asset:Assets/Materials/Paint/Blue.mat3d}}" }, { "surface": "Cream paint", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1, "y": 0, "z": 0.1 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "bcf1df0e-9a8c-4200-811e-cb67dcf51024",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Spray cans",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Spray cans.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Orange paint", "material": "{{Asset:Assets/Materials/Paint/Orange.mat3d}}" }, { "surface": "Tin", "material": "{{Asset:Assets/Materials/Stuff/Zinc.mat3d}}" }, { "surface": "Blue paint", "material": "{{Asset:Assets/Materials/Paint/Blue.mat3d}}" }, { "surface": "Cream paint", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.15, "y": 0, "z": 0.3 }, "rotation": { "x": 0, "y": 0.08716, "z": 0, "w": 0.99619 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Paint",
      "Transform3D": {}
    },
    {
      "uuid": "a3eb292e-3d4d-4c20-80fd-98518fb50797",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Blue splash",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Splash.png}}", "size": { "x": 1.3, "y": 1.3, "z": 0.3 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 } },
      "Transform3D": { "position": { "x": -0.75, "y": 1.75, "z": -1.6 }, "rotation": { "x": 0, "y": 0, "z": 0.34202, "w": 0.93969 } }
    },
    {
      "uuid": "d55c6948-9e6d-4b2d-a42d-1681f82e2451",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Yellow splash",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Splash.png}}", "size": { "x": 1.15, "y": 1.15, "z": 0.8 }, "color": { "r": 0.91373, "g": 0.69804, "b": 0.23529, "a": 1 } },
      "Transform3D": { "position": { "x": 0.85, "y": 1, "z": -1.6 }, "rotation": { "x": 0, "y": 0, "z": 0.98481, "w": 0.17365 } }
    },
    {
      "uuid": "fc567286-5088-488d-9a88-1e2936da274a",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Orange run",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Drips.png}}", "size": { "x": 1.2, "y": 1, "z": 0.3 }, "color": { "r": 0.85098, "g": 0.31373, "b": 0.18039, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": 0.75, "y": 2.05, "z": -1.6 } }
    },
    {
      "uuid": "80d395e0-6dea-40f5-b04f-e7b4797148fb",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Fox",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Fox.png}}", "size": { "x": 1.75, "y": 1.75, "z": 0.3 }, "color": { "r": 1, "g": 1, "b": 1, "a": 1 }, "sort_order": 2, "roughness": 0.35, "roughness_blend": 1 },
      "Transform3D": { "position": { "x": -0.1, "y": 1.42, "z": -1.6 } }
    },
    {
      "uuid": "74e346c1-d4bf-4fa5-8a70-36af0daa5bbe",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Poster",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Poster.png}}", "size": { "x": 0.36, "y": 0.5, "z": 0.2 }, "color": { "r": 1, "g": 1, "b": 1, "a": 1 }, "normal_texture": "{{Asset:Assets/Pictures/Poster normal.png}}", "sort_order": 3 },
      "Transform3D": { "position": { "x": 1.36, "y": 1.55, "z": -1.15 }, "rotation": { "x": 0, "y": 0, "z": 0.01745, "w": 0.99985 } }
    },
    {
      "uuid": "e705a807-ad7a-4696-a568-cf44ae1dff5c",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Arrow",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Arrow.png}}", "size": { "x": 0.9, "y": 0.6, "z": 0.2 }, "color": { "r": 0.12157, "g": 0.49804, "b": 0.50196, "a": 1 } },
      "Transform3D": { "position": { "x": -2.1, "y": 1.35, "z": 0 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "fc66a98f-9f09-4366-a430-8a4d3057838d",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Chalk",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Hopscotch.png}}", "size": { "x": 0.62, "y": 1.95, "z": 0.2 }, "color": { "r": 1, "g": 0.97255, "b": 0.9098, "a": 1 } },
      "Transform3D": { "position": { "x": 0.35, "y": 0, "z": -0.42 }, "rotation": { "x": -0.6861, "y": -0.17106, "z": -0.17106, "w": 0.6861 } }
    },
    {
      "uuid": "a30d9216-75bc-4587-b803-2005212c8634",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -0.5, "y": 0, "z": -0.9 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "d3142999-67a8-4f1c-8ec0-63d55f9b059e",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -0.73, "y": 0, "z": -0.63 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "e71f0b33-6378-436c-8c48-38ad9c35dfda",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -0.76, "y": 0, "z": -0.36 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "a9d073fb-07b7-4a74-ad3e-4a4e2429fa8b",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -0.99, "y": 0, "z": -0.09 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "9dfb9e46-3882-4088-a845-989301962a24",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -1.02, "y": 0, "z": 0.18 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "9e46f99c-ab92-4657-b7d9-f1b992f7f35d",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -1.25, "y": 0, "z": 0.45 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "90bf0831-a87c-4d9a-9a92-36daaa4d0fa5",
      "parent": "817de996-a9d7-4dee-a204-f929cb952ad5",
      "name": "Paw",
      "Decal": { "texture": "{{Asset:Assets/Pictures/Paw.png}}", "size": { "x": 0.13, "y": 0.13, "z": 0.15 }, "color": { "r": 0.18039, "g": 0.49804, "b": 0.65882, "a": 1 }, "sort_order": 1 },
      "Transform3D": { "position": { "x": -1.28, "y": 0, "z": 0.72 }, "rotation": { "x": -0.15305, "y": 0.69035, "z": 0.69035, "w": 0.15305 } }
    },
    {
      "uuid": "665a5547-ce13-4099-8584-a19677a8e8d6",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Lamp to the left",
      "SpotLight3D": { "color": { "r": 1, "g": 0.835, "b": 0.703, "a": 1 }, "intensity": 8200, "range": 5, "radius": 0.05, "angle": 0.8, "blend": 0.8 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -1.1, "y": 2.5, "z": 1.2 }, "rotation": { "x": -0.2041, "y": -0.15153, "z": -0.032, "w": 0.96662 } }
    },
    {
      "uuid": "e5a882fd-4c6e-460e-88af-97cf73694bbe",
      "parent": "ce8d0aa1-e24b-4ac4-9138-008ea9fd6fca",
      "name": "Lamp to the right",
      "SpotLight3D": { "color": { "r": 1, "g": 0.835, "b": 0.703, "a": 1 }, "intensity": 8200, "range": 5, "radius": 0.05, "angle": 0.8, "blend": 0.8 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 1.1, "y": 2.5, "z": 1.2 }, "rotation": { "x": -0.23934, "y": 0.08565, "z": 0.0212, "w": 0.96692 } }
    }
  ]
}
