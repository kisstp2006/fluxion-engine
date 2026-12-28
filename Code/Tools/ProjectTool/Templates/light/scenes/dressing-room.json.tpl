{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "77d8c3a3-c1f6-4672-a658-01990d96e385",
      "name": "Dressing room",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "A mirror", "About": "It shows the other side, as it is at this moment: the world is drawn once more, as it is seen from behind the glass", "Source": "scenes/dressing-room.json: the Mirror 3D on the glass; look at it from another side by dragging" }, { "type": "{{Namespace}}.Comparison", "With": [ "e004a278-a65c-4038-8997-5662276065ba" ], "Without": [ "fa1cc204-02e5-446a-818d-c85abca26e2d" ], "SaidWith": "A mirror", "SaidWithout": "Polished steel: it shows what a reflection finds, a little dim and blurred" } ]
    },
    {
      "uuid": "fc79b918-b0cc-4aea-bf74-ad4fa88c908b",
      "parent": "77d8c3a3-c1f6-4672-a658-01990d96e385",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "ebdea550-b9c3-5cd2-aca3-7d74f602b8d9", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark boards.mat3d}}" } },
        { "uuid": "05c8e0d7-fae3-5fe8-a963-3e9432a3cf11", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Wine.mat3d}}" } },
        { "uuid": "040d481f-0f3e-5f1d-8319-0130d462d5f3", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Wine.mat3d}}" } },
        { "uuid": "5292c9d3-5057-52e3-a49d-4c529f879e06", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Wine.mat3d}}" } }
      ]
    },
    {
      "uuid": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "parent": "77d8c3a3-c1f6-4672-a658-01990d96e385",
      "name": "Corner",
      "Transform3D": { "position": { "x": 0.62, "y": 0, "z": -0.85 }, "rotation": { "x": 0, "y": -0.22495, "z": 0, "w": 0.97437 } }
    },
    {
      "uuid": "17869da7-4435-4ff4-8c9a-697167672c8f",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Dressing table.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "47e29174-1c02-4c3a-9d2c-30c25a94f5fc",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Frame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Mirror frame.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Frame", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 1.38, "z": -0.14 } }
    },
    {
      "uuid": "68e8c8f0-3980-46a0-94bf-e22d2ec952ce",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bottles",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bottles.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Rose glass", "material": "{{Asset:Assets/Materials/Stuff/Rose glass.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" }, { "surface": "Green glass", "material": "{{Asset:Assets/Materials/Stuff/Green glass.mat3d}}" }, { "surface": "Ivory", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Lips", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.52, "y": 0.74, "z": 0.02 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "db26e30b-2862-428c-bc90-0647e9fdc8df",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Tulips",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tulips.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Rose glass", "material": "{{Asset:Assets/Materials/Stuff/Rose glass.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" }, { "surface": "White petal", "material": "{{Asset:Assets/Materials/Stuff/White petal.mat3d}}" }, { "surface": "Rose petal", "material": "{{Asset:Assets/Materials/Stuff/Petal.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0.52, "y": 0.74, "z": -0.02 } }
    },
    {
      "uuid": "bd7b9d3d-3f69-4eb5-a0bd-2f7ac411efb2",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.61, "y": 0.82, "z": -0.075 } }
    },
    {
      "uuid": "559ff7f5-e652-48dc-890e-fdcb6ec4cd0b",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.61, "y": 0.82, "z": -0.075 } }
    },
    {
      "uuid": "c5ff93d5-f38a-423f-886f-9ec15ebade4b",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.61, "y": 1.1, "z": -0.075 } }
    },
    {
      "uuid": "253b7718-107e-4d40-a541-3e577ba17b0e",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.61, "y": 1.1, "z": -0.075 } }
    },
    {
      "uuid": "2f91189f-1886-4aa2-89b9-94b1a4fda817",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.61, "y": 1.38, "z": -0.075 } }
    },
    {
      "uuid": "5bf9ed44-71a5-47af-a6c6-21f1ad957d43",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.61, "y": 1.38, "z": -0.075 } }
    },
    {
      "uuid": "6f07e759-c97f-4ec5-b82b-fde76416a00d",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.61, "y": 1.66, "z": -0.075 } }
    },
    {
      "uuid": "2a881370-738c-4b9e-aa2c-9550dae29f49",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.61, "y": 1.66, "z": -0.075 } }
    },
    {
      "uuid": "ace785b1-2ad3-41c1-ac40-73d2d5e160ea",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.61, "y": 1.94, "z": -0.075 } }
    },
    {
      "uuid": "78d7307c-7f7e-4399-922e-2d905964a2b4",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.61, "y": 1.94, "z": -0.075 } }
    },
    {
      "uuid": "6ea7bae1-618d-4570-b366-5bb8b66f7132",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": -0.305, "y": 1.94, "z": -0.075 } }
    },
    {
      "uuid": "751bf4fd-4fdb-4fb5-874b-c8cdfd9bf12d",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 1.94, "z": -0.075 } }
    },
    {
      "uuid": "90459d6a-cd36-4b75-9ce5-16ec931cf201",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Bulb",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.033 },
      "Material3D": { "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" },
      "Transform3D": { "position": { "x": 0.305, "y": 1.94, "z": -0.075 } }
    },
    {
      "uuid": "13a61c03-0849-4522-bb05-b752f1ed4b9e",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Light of the bulbs to the left",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 480, "range": 4, "radius": 0.06 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": -0.62, "y": 1.45, "z": 0.02 } }
    },
    {
      "uuid": "41b8383e-925a-4a91-ab47-a24968c946e7",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Light of the bulbs to the right",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 480, "range": 4, "radius": 0.06 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0.62, "y": 1.45, "z": 0.02 } }
    },
    {
      "uuid": "e004a278-a65c-4038-8997-5662276065ba",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Glass",
      "Mirror3D": { "width": 1.1, "height": 1, "pixels_high": 900 },
      "Transform3D": { "position": { "x": 0, "y": 1.38, "z": -0.148 } }
    },
    {
      "uuid": "fa1cc204-02e5-446a-818d-c85abca26e2d",
      "parent": "e5be83a6-b5a1-4344-a4cf-1380fc37ab48",
      "name": "Steel",
      "enabled": false,
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 1.1, "y": 1, "z": 1 } },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Steel.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 1.38, "z": -0.148 }, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 } }
    },
    {
      "uuid": "4c3a0cb4-2314-4783-8105-ed716742628d",
      "parent": "77d8c3a3-c1f6-4672-a658-01990d96e385",
      "name": "Pillar",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Round table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": -0.78, "y": 0, "z": 0.3 }, "scale": { "x": 1.3, "y": 1.3, "z": 1.3 } }
    },
    {
      "uuid": "d521aa6e-470b-4361-9550-baa9ee038118",
      "parent": "77d8c3a3-c1f6-4672-a658-01990d96e385",
      "name": "Two faces",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Two faces.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "White face", "material": "{{Asset:Assets/Materials/Paint/Skin.mat3d}}" }, { "surface": "Ink", "material": "{{Asset:Assets/Materials/Paint/Black.mat3d}}" }, { "surface": "Rose", "material": "{{Asset:Assets/Materials/Paint/Rose.mat3d}}" }, { "surface": "Lips", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Blue face", "material": "{{Asset:Assets/Materials/Paint/Blue skin.mat3d}}" }, { "surface": "Tear", "material": "{{Asset:Assets/Materials/Paint/Blue.mat3d}}" }, { "surface": "Collar", "material": "{{Asset:Assets/Materials/Paint/Skin.mat3d}}" }, { "surface": "Red horn", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" }, { "surface": "Gold horn", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -0.78, "y": 0.81, "z": 0.3 }, "rotation": { "x": 0, "y": -0.17365, "z": 0, "w": 0.98481 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } }
    }
  ]
}
