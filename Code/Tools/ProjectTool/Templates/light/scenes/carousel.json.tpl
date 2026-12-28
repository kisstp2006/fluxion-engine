{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Carousel",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "While the shutter is open", "About": "What moves is smeared as far as it goes in that time, here a thirtieth of a second. So a film is smooth at 24 pictures a second", "Source": "scenes/carousel.json: Motion Blur 3D, and the Shutter of the camera in scenes/main.json" }, { "type": "{{Namespace}}.Comparison", "LookWith": "76b9d400-0cae-4006-a94a-bd86bb409686", "LookWithout": "f4a59c6f-6ac0-4073-8512-3ac139ffb4a7", "SaidWith": "A shutter that is open for 1/30 s", "SaidWithout": "One that is open for no time at all" } ]
    },
    {
      "uuid": "809645b3-1bc7-4d62-9536-6c24ef20e170",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "4d0e3090-5ffc-5f28-9e88-a4906ee6f757", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Paint/Slab.mat3d}}" } },
        { "uuid": "236e9352-c85c-57b6-9147-4a2d874a509c", "path": "Ceiling", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Midnight.mat3d}}" } },
        { "uuid": "84210f20-b68c-580a-ad5e-be07d859cd22", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Midnight.mat3d}}" } },
        { "uuid": "34abffe9-9fdd-5b2e-b76f-578f57375aec", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Midnight.mat3d}}" } },
        { "uuid": "8438152d-f894-5fcb-bbd6-ed5516547dd1", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Midnight.mat3d}}" } }
      ]
    },
    {
      "uuid": "dc4e81f5-3e27-4d17-a33c-0299734a7505",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Foot",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Carousel foot.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "White", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Gold", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.15 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } }
    },
    {
      "uuid": "a2d626cc-c125-4f02-be7f-abac1bcbbc82",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Carousel",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Carousel.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Red", "material": "{{Asset:Assets/Materials/Paint/Red.mat3d}}" }, { "surface": "Bulbs", "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" }, { "surface": "White", "material": "{{Asset:Assets/Materials/Paint/Cream.mat3d}}" }, { "surface": "Gold", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" }, { "surface": "Chain", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" }, { "surface": "Teal seat", "material": "{{Asset:Assets/Materials/Paint/Teal.mat3d}}" }, { "surface": "Yellow seat", "material": "{{Asset:Assets/Materials/Paint/Yellow.mat3d}}" }, { "surface": "Rose seat", "material": "{{Asset:Assets/Materials/Paint/Rose.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.15 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } },
      "scripts": [ { "type": "{{Namespace}}.GoesRound", "Stand": "08eedca9-cd4a-4929-9e98-0e1c10737665", "Seconds": 16, "SecondsSeen": 3 } ]
    },
    {
      "uuid": "4cde2ce6-88dc-47b6-a9db-6e2ee5618c69",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Light under the roof",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 1400, "range": 4.6, "radius": 0.12 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0, "y": 1.72, "z": 0.85 } }
    },
    {
      "uuid": "2652c164-12be-411f-b070-70f28332e5ea",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Light of the bulbs",
      "PointLight3D": { "color": { "r": 1, "g": 0.654, "b": 0.343, "a": 1 }, "intensity": 800, "range": 3.2, "radius": 0.3 },
      "Transform3D": { "position": { "x": 0, "y": 2.3, "z": 0.9 } }
    },
    {
      "uuid": "76b9d400-0cae-4006-a94a-bd86bb409686",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5.3, "maximum_ev100": 5.3, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "MotionBlur3D": { "most_blur": 0.08 }
    },
    {
      "uuid": "f4a59c6f-6ac0-4073-8512-3ac139ffb4a7",
      "parent": "08eedca9-cd4a-4929-9e98-0e1c10737665",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5.3, "maximum_ev100": 5.3, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    }
  ]
}
