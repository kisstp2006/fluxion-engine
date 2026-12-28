{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Lantern garden",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "What glows is a lamp", "About": "There is no lamp in this room. The paper gives off 420 candela a square metre, and that lights the stones, the bamboo and the walls", "Source": "Assets/Materials/Glow/Paper.mat3d: Emission; and GI Mode of the lanterns that only glow in scenes/lantern-garden.json" }, { "type": "{{Namespace}}.Comparison", "With": [ "2aca2639-a95b-4807-8a86-e2c0573aed5e" ], "Without": [ "b8aebd22-cc87-4720-832e-ae65de9dc129" ], "LookWith": "07b69fa4-2a75-4dd3-8216-08ca915edf8e", "LookWithout": "058aef2e-a4ad-41a3-9c8e-6d27dabb7dbe", "SaidWith": "The paper lights what is round it", "SaidWithout": "The paper only looks bright" } ]
    },
    {
      "uuid": "12567de5-fc93-4ff3-a76d-591016352106",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "b0abf34a-58f4-5058-9032-784cbc6e26b6", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark water.mat3d}}" } },
        { "uuid": "b0f668d6-4030-5426-8fab-7a902e1de0bb", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Lilac.mat3d}}" } },
        { "uuid": "c16fe78f-430b-594d-afe9-2295876b8102", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Lilac.mat3d}}" } },
        { "uuid": "d5430a9e-2301-530f-9c6c-8ea93d39a00b", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Lilac.mat3d}}" } },
        { "uuid": "3d3c4949-5d39-54fd-be1b-56cdebc3cbcc", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Lilac.mat3d}}" } }
      ]
    },
    {
      "uuid": "5211f040-d0c2-48e7-a880-6da48c4e4ee1",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Bamboo",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bamboo.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stalk", "material": "{{Asset:Assets/Materials/Stuff/Bamboo.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.65, "y": 0, "z": -0.95 }, "rotation": { "x": 0, "y": 0.08716, "z": 0, "w": 0.99619 } }
    },
    {
      "uuid": "10a393d5-f063-4fcb-82a7-66df54b659c9",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "More bamboo",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bamboo.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stalk", "material": "{{Asset:Assets/Materials/Stuff/Bamboo.mat3d}}" }, { "surface": "Leaf", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.55, "y": 0, "z": -0.6 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 }, "scale": { "x": 0.96, "y": 0.96, "z": 0.96 } }
    },
    {
      "uuid": "705eb9dc-f203-4552-bed2-ce19de5d309b",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Rocks",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rocks.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Wet rock.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "2aca2639-a95b-4807-8a86-e2c0573aed5e",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Lanterns that light",
      "instance": "{{Asset:scenes/lanterns.json}}",
      "Transform3D": {}
    },
    {
      "uuid": "b8aebd22-cc87-4720-832e-ae65de9dc129",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Lanterns that only glow",
      "enabled": false,
      "instance": "{{Asset:scenes/lanterns.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "fb1dfaf8-11c3-54b3-af15-66c0b8b00b90", "path": "Lantern", "MeshInstance3D": { "gi_mode": "off" } },
        { "uuid": "c33d2899-f7e9-5959-a750-5a1fdd811713", "path": "Lantern", "MeshInstance3D": { "gi_mode": "off" } },
        { "uuid": "93ea9614-b6c9-512f-b6c9-45a1ca611f8d", "path": "Lantern", "MeshInstance3D": { "gi_mode": "off" } },
        { "uuid": "e32a47fe-8824-5ece-98a3-f877c861368e", "path": "Lantern", "MeshInstance3D": { "gi_mode": "off" } },
        { "uuid": "0bca71b1-3e53-52ea-a358-351c4b57b037", "path": "Lantern", "MeshInstance3D": { "gi_mode": "off" } }
      ]
    },
    {
      "uuid": "07b69fa4-2a75-4dd3-8216-08ca915edf8e",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5.4, "maximum_ev100": 5.4, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    },
    {
      "uuid": "058aef2e-a4ad-41a3-9c8e-6d27dabb7dbe",
      "parent": "bd85b9d2-c4f4-4cae-a6b4-66b526884979",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5.4, "maximum_ev100": 5.4, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32, "screen_space": false }
    }
  ]
}
