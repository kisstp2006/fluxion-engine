{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "7d0ebc3e-edd7-4fb8-8e43-3997a37cf94b",
      "name": "World",
      "Environment": { "ambient_intensity": 4, "ambient_color": { "r": 0.55, "g": 0.68, "b": 1, "a": 1 }, "tonemap": "ag_x", "glow": true, "glow_intensity": 0.05 },
      "World3D": {}
    },
    {
      "uuid": "fb8f4198-d5d1-4296-924f-a12fcdf14d79",
      "name": "Camera",
      "Camera3D": { "field_of_view": 0.65, "far": 60, "jitter": true, "aperture": 2.4 },
      "AudioListener3D": {},
      "DepthOfField3D": { "focus_distance": 18 },
      "Lens3D": { "vignette": 0.3 },
      "Exposure3D": { "mode": "fixed", "ev100": 5.3, "local": false },
      "PicturePasses3D": { "passes": [ { "pass": "{{Asset:Assets/Passes/Lines.matpass}}", "strength": 0 }, { "pass": "{{Asset:Assets/Passes/Ink.matpass}}", "strength": 0 }, { "pass": "{{Asset:Assets/Passes/Pixels.matpass}}", "strength": 0 }, { "pass": "{{Asset:Assets/Passes/Television.matpass}}", "strength": 0 }, { "pass": "{{Asset:Assets/Passes/Rings.matpass}}", "strength": 0 } ] },
      "Transform3D": { "position": { "x": 0, "y": 10, "z": 18.2 }, "rotation": { "x": -0.25038, "y": 0, "z": 0, "w": 0.96815 } },
      "scripts": [ { "type": "{{Namespace}}.TourCamera", "Stands": "0575b3fc-4913-4115-9463-c5593ac30492", "First": "f5110699-4a93-4008-84ba-420a5b34a59b", "Title": "e0d9e67e-2fb4-48fc-82cb-0362acc88d2f", "About": "767aa82c-2d3d-4794-b1a6-e48018bf9dc0", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Overview": "Shader Showcase", "Distance": 2.3, "Farthest": 1.3, "Middle": 0.36, "Climb": 0.3, "RoomFrom": [-10.2, 0.35, -7.3], "RoomTo": [10.2, 10.2, 18.8] }, { "type": "{{Namespace}}.KeepsSharp" }, { "type": "{{Namespace}}.PointsAtStand", "Ring": "20474e65-220f-4491-83e8-e3e02df1226e" }, { "type": "{{Namespace}}.ArrivalSound", "Note": "086aef50-0b18-488c-ac82-1647b4bf4072" } ]
    },
    {
      "uuid": "086aef50-0b18-488c-ac82-1647b4bf4072",
      "parent": "fb8f4198-d5d1-4296-924f-a12fcdf14d79",
      "name": "Note",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Note.wav}}", "volume_db": -14 }
    },
    {
      "uuid": "20474e65-220f-4491-83e8-e3e02df1226e",
      "name": "Ring round the one pointed at",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "torus", "radius": 1, "tube_radius": 0.018, "segments": 96 },
      "Material3D": { "material": "{{Asset:Assets/Hall/Pointed.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.02, "z": 0 }, "scale": { "x": 0.001, "y": 0.001, "z": 0.001 } }
    },
    {
      "uuid": "0c815c11-2f99-4fa6-8a03-7707e36c096a",
      "name": "Hall",
      "instance": "{{Asset:scenes/hall.json}}"
    },
    {
      "uuid": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Stands",
      "Transform3D": {}
    },
    {
      "uuid": "44a7d63a-b00a-4bc8-8538-69307fac6d31",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Masks",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": -7.2, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "fc8595d1-3ad6-5c9d-8343-23d0d22bb329", "path": "Name", "Label3D": { "text": "MASKS" } }, { "uuid": "568c77ee-4c1c-55bd-81ba-63ef5c0dc52f", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } }, { "uuid": "200bb698-a172-5632-98de-b013e3600c06", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } } ]
    },
    {
      "uuid": "f5110699-4a93-4008-84ba-420a5b34a59b",
      "parent": "44a7d63a-b00a-4bc8-8538-69307fac6d31",
      "name": "Snow",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.7, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Snow", "About": "It lies on what faces up: the shader asks each point which way it looks", "Source": "Assets/Masks/Snow.shader3d", "Middle": 0.28 }, { "type": "{{Namespace}}.SwingValue", "Material": "{{Asset:Assets/Masks/Snow.mat3d}}", "Value": "snow", "Lowest": 0.05, "Highest": 0.74, "Seconds": 16 }, { "type": "{{Namespace}}.WrittenOrNodes", "Thing": "3ca81fff-2dc4-4e3d-83c9-b0f535a5be29", "Nodes": "{{Asset:Assets/Masks/Snow.mtlx}}", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Told": "Now of nodes: Assets/Masks/Snow.mtlx" }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Masks/Snow.mat3d}}", "Value": "snow" } ],
      "changes": [ { "uuid": "0d4a0d4d-92fd-5948-a3ae-9f2661fdd2ed", "path": "Plate/Plaque", "Label3D": { "text": "Snow" } }, { "uuid": "debdc721-60f7-58df-a7d8-d260a412b8dc", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } ] } } ]
    },
    {
      "uuid": "93be2055-f76e-4083-a18d-d903a7a73523",
      "parent": "f5110699-4a93-4008-84ba-420a5b34a59b",
      "name": "Keeps the nodes ready",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.02 },
      "Material3D": { "material": "{{Asset:Assets/Masks/Snow.mtlx}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.15, "z": 0 } }
    },
    {
      "uuid": "3ca81fff-2dc4-4e3d-83c9-b0f535a5be29",
      "parent": "f5110699-4a93-4008-84ba-420a5b34a59b",
      "name": "Hut",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Masks/Hut.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Masks/Snow.mat3d}}" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Window", "material": "{{Asset:Assets/Masks/Window.mat3d}}" } ] },
      "Transform3D": { "rotation": { "x": 0, "y": -0.15643, "z": 0, "w": 0.98769 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "4399ea93-0d67-47fc-b8aa-65b1a55b6847",
      "parent": "44a7d63a-b00a-4bc8-8538-69307fac6d31",
      "name": "Moss",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.8, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Moss", "About": "It grows up to a height, and above it the stone is wet: the shader asks how high a point is", "Source": "Assets/Masks/Moss.shader3d", "Distance": 2.9, "Middle": 0.5 }, { "type": "{{Namespace}}.SwingValue", "Material": "{{Asset:Assets/Masks/Moss.mat3d}}", "Value": "level", "Lowest": 0.45, "Highest": 1.4, "Seconds": 20 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Masks/Moss.mat3d}}", "Value": "level" } ],
      "changes": [ { "uuid": "8ca353e7-94b9-5d91-835c-04eee76f16fd", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "54739d85-3e09-5d04-92f3-94d253e0fb94", "path": "Plate/Plaque", "Label3D": { "text": "Moss" } }, { "uuid": "4344124a-9c55-5140-a7db-b28a06582af5", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } ] } } ]
    },
    {
      "uuid": "1738923f-e941-42d2-800b-a5149d5360ce",
      "parent": "4399ea93-0d67-47fc-b8aa-65b1a55b6847",
      "name": "Column",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Masks/Column.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Masks/Moss.mat3d}}" },
      "Transform3D": { "rotation": { "x": 0, "y": 0.96593, "z": 0, "w": 0.25882 } }
    },
    {
      "uuid": "c5e6f3e4-ce02-4cb6-ad28-c65318e10582",
      "parent": "44a7d63a-b00a-4bc8-8538-69307fac6d31",
      "name": "Vanishing",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.4, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Vanishing", "About": "The nearer you come, the more of the shell is gone: the shader asks how far away the camera is", "Source": "Assets/Masks/Vanishing.shader3d", "Middle": 0.41 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Masks/Vanishing.mat3d}}", "Value": "begins_at" } ],
      "changes": [ { "uuid": "0ae0a5c3-2476-5569-8b8c-6da513ab471d", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "ce3fa590-2298-583c-8890-fd9b43aab7a9", "path": "Plate/Plaque", "Label3D": { "text": "Vanishing" } }, { "uuid": "027065c8-60e6-5cbe-8a97-7227bab50c58", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } ] } } ]
    },
    {
      "uuid": "b94b7528-5cd0-4b94-b01c-b4e3b9828833",
      "parent": "c5e6f3e4-ce02-4cb6-ad28-c65318e10582",
      "name": "Egg",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Masks/Egg.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Egg", "material": "{{Asset:Assets/Masks/Vanishing.mat3d}}" }, { "surface": "Painted", "material": "{{Asset:Assets/Shared/Painted.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "14c59fe0-8bf3-4c3f-ae11-bf3bc37b1ad9",
      "parent": "c5e6f3e4-ce02-4cb6-ad28-c65318e10582",
      "name": "Crystals",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Masks/Crystals.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Masks/Crystals.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.32, "z": 0 }, "scale": { "x": 0.92, "y": 0.92, "z": 0.92 } }
    },
    {
      "uuid": "9ef2fe6b-ecc6-4677-ba4c-21b6be155b6b",
      "parent": "c5e6f3e4-ce02-4cb6-ad28-c65318e10582",
      "name": "Light of the crystals",
      "PointLight3D": { "color": { "r": 0.1, "g": 0.8, "b": 1, "a": 1 }, "intensity": 260, "range": 2.5, "radius": 0.08 },
      "Transform3D": { "position": { "x": 0, "y": 0.62, "z": 0 } }
    },
    {
      "uuid": "4a7740cc-5467-4e44-af54-33c58200b095",
      "parent": "44a7d63a-b00a-4bc8-8538-69307fac6d31",
      "name": "Gilding",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.3, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Gilding", "About": "Two materials on one thing, and noise says where the one ends and the other begins", "Source": "Assets/Masks/Gilding.shader3d", "Middle": 0.38 }, { "type": "{{Namespace}}.SwingValue", "Material": "{{Asset:Assets/Masks/Gilding.mat3d}}", "Value": "gold", "Lowest": 0.12, "Highest": 0.9, "Seconds": 18 }, { "type": "{{Namespace}}.WrittenOrNodes", "Thing": "3a7ec5b1-eccf-4931-9767-5948ffb538ee", "Nodes": "{{Asset:Assets/Masks/Gilding.mtlx}}", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Told": "Now of nodes: Assets/Masks/Gilding.mtlx" }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Masks/Gilding.mat3d}}", "Value": "gold" } ],
      "changes": [ { "uuid": "add85791-cd55-5c27-9e3f-020931392849", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "dd9ded39-0060-5c02-a0c2-d872ce96eeaf", "path": "Plate/Plaque", "Label3D": { "text": "Gilding" } }, { "uuid": "618d105f-f03b-5147-83df-f2d261954b37", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Masks.mat3d}}" } ] } } ]
    },
    {
      "uuid": "280d8abd-207e-4712-a1db-565e7c301dc0",
      "parent": "4a7740cc-5467-4e44-af54-33c58200b095",
      "name": "Keeps the nodes ready",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.02 },
      "Material3D": { "material": "{{Asset:Assets/Masks/Gilding.mtlx}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.15, "z": 0 } }
    },
    {
      "uuid": "3a7ec5b1-eccf-4931-9767-5948ffb538ee",
      "parent": "4a7740cc-5467-4e44-af54-33c58200b095",
      "name": "Vase",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Masks/Vase.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Masks/Gilding.mat3d}}" },
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Turns", "Seconds": 40 } ]
    },
    {
      "uuid": "b2035c0d-a3f7-4f87-8de7-236adb205bec",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Patterns",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": -4.5, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "ac4e802c-fe1d-595a-8889-10298ff7c4cc", "path": "Name", "Label3D": { "text": "PATTERNS" } }, { "uuid": "2d22aa2b-9eb2-5aa5-b889-ae79ef8afb23", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } }, { "uuid": "1633f34c-8c78-5331-8d8d-4f426033133f", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } } ]
    },
    {
      "uuid": "d2f31c96-73a5-4af1-b3dd-ed9fd37a6e37",
      "parent": "b2035c0d-a3f7-4f87-8de7-236adb205bec",
      "name": "Joined shapes",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.8, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Joined shapes", "About": "No picture: the shader asks how far away a box and three balls are, and joins the answers softly", "Source": "Assets/Patterns/Shapes.shader3d", "Distance": 2.7, "Middle": 0.52 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Patterns/Shapes.mat3d}}", "Value": "softness" } ],
      "changes": [ { "uuid": "3fb29223-aa94-59d2-96b0-9247a575b095", "path": "Plate/Plaque", "Label3D": { "text": "Joined shapes" } }, { "uuid": "777299a4-65e3-58d0-b4c5-bab4591cbf69", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } ] } } ]
    },
    {
      "uuid": "7a3523a2-395d-4cef-8e5e-5ebd22ab5419",
      "parent": "d2f31c96-73a5-4af1-b3dd-ed9fd37a6e37",
      "name": "Disc",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Patterns/Shapes.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.68, "z": 0 }, "rotation": { "x": 0.65606, "y": 0, "z": 0, "w": 0.75471 }, "scale": { "x": 1.12, "y": 1.12, "z": 1.12 } }
    },
    {
      "uuid": "75f625dc-1682-4e64-8ba1-961b4890c1b6",
      "parent": "d2f31c96-73a5-4af1-b3dd-ed9fd37a6e37",
      "name": "Rim",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "torus", "radius": 0.575, "tube_radius": 0.035, "segments": 96 },
      "Material3D": { "material": "{{Asset:Assets/Hall/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.68, "z": 0 }, "rotation": { "x": 0.65606, "y": 0, "z": 0, "w": 0.75471 } }
    },
    {
      "uuid": "c7b41b40-b256-4ef7-b08b-24a39289c0f7",
      "parent": "d2f31c96-73a5-4af1-b3dd-ed9fd37a6e37",
      "name": "Back",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.6783, "z": -0.0119 }, "rotation": { "x": 0.75471, "y": 0, "z": 0, "w": -0.65606 }, "scale": { "x": 1.12, "y": 1.12, "z": 1.12 } }
    },
    {
      "uuid": "48af9b2a-8def-4027-b499-0482226364d6",
      "parent": "d2f31c96-73a5-4af1-b3dd-ed9fd37a6e37",
      "name": "Foot",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.44, "y": 0.13, "z": 0.3 } },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.065, "z": 0 } }
    },
    {
      "uuid": "bbfa605d-c9e8-4ed1-8fab-6dfe787d8b3a",
      "parent": "b2035c0d-a3f7-4f87-8de7-236adb205bec",
      "name": "Turning tiles",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.6, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Turning tiles", "About": "One tile, laid ninety times: the number of its cell says how each is turned, and when", "Source": "Assets/Patterns/Tiles.shader3d", "Middle": 0.28 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Patterns/Tiles.mat3d}}", "Value": "band" } ],
      "changes": [ { "uuid": "62e4b9f1-5c67-5093-b584-8aa2f2b0fd2b", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "cc7c6f58-715c-500d-b24a-418883c17240", "path": "Plate/Plaque", "Label3D": { "text": "Turning tiles" } }, { "uuid": "154e4de9-d540-57d2-b4f6-44815443f09c", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } ] } } ]
    },
    {
      "uuid": "9a4022bf-9f69-479d-b843-422f797dd46e",
      "parent": "bbfa605d-c9e8-4ed1-8fab-6dfe787d8b3a",
      "name": "Stool",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Patterns/Stool.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Tiles", "material": "{{Asset:Assets/Patterns/Tiles.mat3d}}" }, { "surface": "Painted", "material": "{{Asset:Assets/Shared/Glazed.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "1c285476-63c0-421f-b091-4a4538bd9f9e",
      "parent": "b2035c0d-a3f7-4f87-8de7-236adb205bec",
      "name": "Fire",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.8, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Fire", "About": "Noise that goes up. How hot a point is gives it its colour, and how much it hides", "Source": "Assets/Patterns/Fire.shader3d", "Distance": 2.9, "Middle": 0.54 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Patterns/Fire.mat3d}}", "Value": "ragged" } ],
      "changes": [ { "uuid": "f351f72b-b5c8-5b21-8cf2-dba51e5ccf0a", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "ec9be267-0fb9-567c-b4ef-c17297add443", "path": "Plate/Plaque", "Label3D": { "text": "Fire" } }, { "uuid": "69da4c36-d4ef-548c-abd3-fa38c3ecdfde", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } ] } } ]
    },
    {
      "uuid": "551663fe-6719-4b87-a013-a6c7c0453dc7",
      "parent": "1c285476-63c0-421f-b091-4a4538bd9f9e",
      "name": "Brazier",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Patterns/Brazier.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Iron", "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" }, { "surface": "Coals", "material": "{{Asset:Assets/Patterns/Coals.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "0e5bc54d-9cd2-46cf-9364-bdd7eb17aac7",
      "parent": "1c285476-63c0-421f-b091-4a4538bd9f9e",
      "name": "Flame",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Fire.wav}}", "volume_db": -10, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.2, "max_distance": 7 },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Patterns/Flame.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Patterns/Fire.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.36, "z": 0 }, "scale": { "x": 1.05, "y": 0.95, "z": 1.05 } }
    },
    {
      "uuid": "91acaa03-33b2-4426-99bf-4d2c3c7071fc",
      "parent": "1c285476-63c0-421f-b091-4a4538bd9f9e",
      "name": "Light of the fire",
      "PointLight3D": { "color": { "r": 1, "g": 0.42, "b": 0.12, "a": 1 }, "intensity": 1500, "range": 4, "radius": 0.08 },
      "Transform3D": { "position": { "x": 0, "y": 0.72, "z": 0.1 } }
    },
    {
      "uuid": "2949f46e-72cb-41f2-8a5f-4032f1206ec0",
      "parent": "b2035c0d-a3f7-4f87-8de7-236adb205bec",
      "name": "Lamps",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.5, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Lamps", "About": "The picture is read once for each lamp. Come near: every lamp is red, green and blue", "Source": "Assets/Patterns/Lamps.shader3d", "Middle": 0.52 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Patterns/Lamps.mat3d}}", "Value": "speed" } ],
      "changes": [ { "uuid": "a671619c-e3e5-5cf6-9325-be2714a18720", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "1e573a51-e522-5238-b8d2-916c9b40f34e", "path": "Plate/Plaque", "Label3D": { "text": "Lamps" } }, { "uuid": "6025c3ef-5ed4-53ec-9ef8-1869292b637e", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Patterns.mat3d}}" } ] } } ]
    },
    {
      "uuid": "f3a86099-2df4-426d-82db-df6b649baa18",
      "parent": "2949f46e-72cb-41f2-8a5f-4032f1206ec0",
      "name": "Screen",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.28, "y": 0.512, "z": 0.02 } },
      "Material3D": { "material": "{{Asset:Assets/Patterns/Lamps.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.68, "z": 0.032 } }
    },
    {
      "uuid": "dd0c7164-f11b-41af-92ba-44cd5014b660",
      "parent": "2949f46e-72cb-41f2-8a5f-4032f1206ec0",
      "name": "Case",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.36, "y": 0.592, "z": 0.07 } },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.68, "z": 0 } }
    },
    {
      "uuid": "5b0674fd-0a3d-4939-a082-b19c93fbf8f6",
      "parent": "2949f46e-72cb-41f2-8a5f-4032f1206ec0",
      "name": "Post",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.035, "height": 0.4 },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.2, "z": 0 } }
    },
    {
      "uuid": "2430a430-8cf8-4e34-b574-0f586610d3fd",
      "parent": "2949f46e-72cb-41f2-8a5f-4032f1206ec0",
      "name": "Foot",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.26, "height": 0.03 },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.015, "z": 0 } }
    },
    {
      "uuid": "105698ea-f170-4dc4-bd4c-bb0553b13f0c",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Projections",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": -1.8, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "80e7b3c9-e14e-5211-9a76-632bfa11644e", "path": "Name", "Label3D": { "text": "PROJECTIONS" } }, { "uuid": "1fd9436f-a1ac-5334-80b2-f87b92d29103", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } }, { "uuid": "6087a3c8-a4f5-5b4e-af95-c27197437507", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } } ]
    },
    {
      "uuid": "3ffcb5a2-656a-491e-8c1f-7e43f6f52acc",
      "parent": "105698ea-f170-4dc4-bd4c-bb0553b13f0c",
      "name": "Three ways",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.1, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Three ways", "About": "Left, the picture as the mesh has it; right, thrown on from three sides. There is no seam and no pole on it", "Source": "Assets/Projections/ThreeWays.shader3d and, for the left one, Plain.shader3d", "Middle": 0.26 }, { "type": "{{Namespace}}.WrittenOrNodes", "Thing": "2009980d-19dd-40f1-821f-0f2dc19815f3", "Nodes": "{{Asset:Assets/Projections/ThreeWays.mtlx}}", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Told": "Now of nodes: Assets/Projections/ThreeWays.mtlx" }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Projections/ThreeWays.mat3d}}", "Value": "size" } ],
      "changes": [ { "uuid": "4af64317-f274-5f32-ab95-d88473f64e9b", "path": "Plate/Plaque", "Label3D": { "text": "Three ways" } }, { "uuid": "81dd1408-616d-590d-a03e-2af5ea1fd0f9", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } ] } } ]
    },
    {
      "uuid": "a436a928-4771-4712-b1db-bb55f8c2da4c",
      "parent": "3ffcb5a2-656a-491e-8c1f-7e43f6f52acc",
      "name": "Keeps the nodes ready",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.02 },
      "Material3D": { "material": "{{Asset:Assets/Projections/ThreeWays.mtlx}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.15, "z": 0 } }
    },
    {
      "uuid": "1fd74ea3-6a7b-4d02-ac62-ac1fbc4321f5",
      "parent": "3ffcb5a2-656a-491e-8c1f-7e43f6f52acc",
      "name": "Plain rock",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Projections/Rock.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Projections/Plain.mat3d}}" },
      "Transform3D": { "position": { "x": -0.38, "y": -0.004, "z": 0.05 } }
    },
    {
      "uuid": "2009980d-19dd-40f1-821f-0f2dc19815f3",
      "parent": "3ffcb5a2-656a-491e-8c1f-7e43f6f52acc",
      "name": "Rock without seams",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Projections/Rock.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Projections/ThreeWays.mat3d}}" },
      "Transform3D": { "position": { "x": 0.38, "y": -0.004, "z": 0.05 } }
    },
    {
      "uuid": "c0fa08fb-4916-42d6-a631-c376aff8bdeb",
      "parent": "105698ea-f170-4dc4-bd4c-bb0553b13f0c",
      "name": "Deep stones",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.8, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Deep stones", "About": "It is flat. The shader follows the look down in small steps until it meets stone", "Source": "Assets/Projections/DeepStones.shader3d", "Middle": 0.36 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Projections/DeepStones.mat3d}}", "Value": "depth" } ],
      "changes": [ { "uuid": "b5ffba7d-c53b-59ec-8893-2207838cd0e7", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "5db7607d-9ea4-5a45-92f6-244f1f32ff0f", "path": "Plate/Plaque", "Label3D": { "text": "Deep stones" } }, { "uuid": "a6b6854a-1582-557b-bd9f-4973296a25ef", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } ] } } ]
    },
    {
      "uuid": "e569e2a4-703d-41ef-8768-09126259f002",
      "parent": "c0fa08fb-4916-42d6-a631-c376aff8bdeb",
      "name": "Disc",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Projections/DeepStones.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.48, "z": 0 }, "rotation": { "x": 0.40674, "y": 0, "z": 0, "w": 0.91355 }, "scale": { "x": 1.3, "y": 1.3, "z": 1.3 } }
    },
    {
      "uuid": "8f8b6e74-7d9f-4aa1-ba9f-66b0654ccdcb",
      "parent": "c0fa08fb-4916-42d6-a631-c376aff8bdeb",
      "name": "Rim",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "torus", "radius": 0.665, "tube_radius": 0.035, "segments": 96 },
      "Material3D": { "material": "{{Asset:Assets/Hall/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.48, "z": 0 }, "rotation": { "x": 0.40674, "y": 0, "z": 0, "w": 0.91355 } }
    },
    {
      "uuid": "d40c5980-ee22-4192-a975-00b634f29288",
      "parent": "c0fa08fb-4916-42d6-a631-c376aff8bdeb",
      "name": "Back",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.472, "z": -0.0089 }, "rotation": { "x": 0.91355, "y": 0, "z": 0, "w": -0.40674 }, "scale": { "x": 1.3, "y": 1.3, "z": 1.3 } }
    },
    {
      "uuid": "3ce41b8e-bd53-460f-94fc-712e7e46f605",
      "parent": "105698ea-f170-4dc4-bd4c-bb0553b13f0c",
      "name": "Rooms",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.6, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Rooms", "About": "Behind the windows there is nothing: the shader reckons where the look would meet walls, floor and lamp", "Source": "Assets/Projections/Rooms.shader3d", "Distance": 3.1, "Middle": 0.6 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Projections/Rooms.mat3d}}", "Value": "room_depth" } ],
      "changes": [ { "uuid": "0559927b-e359-5e17-b7d3-9f3378bb1786", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "f587fdbd-3676-53e2-928e-2efe66d25793", "path": "Plate/Plaque", "Label3D": { "text": "Rooms" } }, { "uuid": "c0076d91-9571-5666-82d0-283ac82196a4", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } ] } } ]
    },
    {
      "uuid": "e2475e96-7273-4838-80fa-89614f5831e3",
      "parent": "3ce41b8e-bd53-460f-94fc-712e7e46f605",
      "name": "House",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.56, "y": 1.05, "z": 0.56 } },
      "Material3D": { "material": "{{Asset:Assets/Projections/Rooms.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.575, "z": 0 }, "rotation": { "x": 0, "y": 0.20791, "z": 0, "w": 0.97815 } }
    },
    {
      "uuid": "7f8688cf-4b24-4bcd-8f35-09176c7e91cf",
      "parent": "3ce41b8e-bd53-460f-94fc-712e7e46f605",
      "name": "Roof",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Projections/Roof.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Painted.mat3d}}" },
      "Transform3D": { "rotation": { "x": 0, "y": 0.20791, "z": 0, "w": 0.97815 } }
    },
    {
      "uuid": "870499d5-4f63-4d36-a852-b488626b8665",
      "parent": "105698ea-f170-4dc4-bd4c-bb0553b13f0c",
      "name": "Flow",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.5, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Flow", "About": "A small picture tells the water which way it goes, and the ripples are pushed along", "Source": "Assets/Projections/Flow.shader3d", "Distance": 2.1, "Middle": 0.16, "Climb": 0.72 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Projections/Flow.mat3d}}", "Value": "speed" } ],
      "changes": [ { "uuid": "0385d83a-29f8-5b0e-9fde-b4571f37e281", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "99ef7371-d69c-5fb6-9683-a77d428f4ee1", "path": "Plate/Plaque", "Label3D": { "text": "Flow" } }, { "uuid": "0da3ce87-8c27-5c9f-b143-ad5f8a972616", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Projections.mat3d}}" } ] } } ]
    },
    {
      "uuid": "5e85fddc-f8d2-4b67-800a-ea6524d3faa1",
      "parent": "870499d5-4f63-4d36-a852-b488626b8665",
      "name": "Basin",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Projections/Basin.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Basin", "material": "{{Asset:Assets/Projections/Basin.mat3d}}" }, { "surface": "Stones", "material": "{{Asset:Assets/Projections/Wet stone.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "12d5763c-1a73-49d0-b61b-4f14a769c5fe",
      "parent": "870499d5-4f63-4d36-a852-b488626b8665",
      "name": "Water",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Stream.wav}}", "volume_db": -20, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.2, "max_distance": 7 },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Projections/Flow.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.238, "z": 0 }, "scale": { "x": 1.27, "y": 1.27, "z": 1.27 } }
    },
    {
      "uuid": "552438ee-fecf-4632-8622-0a270e4f4311",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Moved corners",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": 1.8, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "528c308c-3949-57b5-b8ff-ad75ee8959e3", "path": "Name", "Label3D": { "text": "MOVED CORNERS" } }, { "uuid": "b23b38c5-9abf-563e-817d-9f26d8c907fd", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } }, { "uuid": "52ab0832-e7c0-59e5-b59d-2f3e27856a96", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } } ]
    },
    {
      "uuid": "c07a817e-45eb-4f6e-b2c4-1e68a9af7852",
      "parent": "552438ee-fecf-4632-8622-0a270e4f4311",
      "name": "Flag",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.5, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Flag", "About": "The shader moves the corners of a flat cloth: at the pole not at all, and the farther out the more", "Source": "Assets/Corners/Flag.shader3d", "Distance": 2.9, "Middle": 0.64 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Corners/Flag.mat3d}}", "Value": "swing" } ],
      "changes": [ { "uuid": "f0b1e967-7d7a-5e0e-8c52-40619642f640", "path": "Plate/Plaque", "Label3D": { "text": "Flag" } }, { "uuid": "69bfcc59-5f97-5b67-9b1a-3dc096383f8e", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } ] } } ]
    },
    {
      "uuid": "ce8c3476-70a1-4085-88f8-3b91e8a71562",
      "parent": "c07a817e-45eb-4f6e-b2c4-1e68a9af7852",
      "name": "Cloth",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Corners/Cloth.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Corners/Flag.mat3d}}" },
      "Transform3D": { "position": { "x": -0.43, "y": 1.32, "z": 0 } }
    },
    {
      "uuid": "0bdea4c1-657e-4bf1-9d26-e3cfb32d90bc",
      "parent": "c07a817e-45eb-4f6e-b2c4-1e68a9af7852",
      "name": "Pole",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.02, "height": 1.42 },
      "Material3D": { "material": "{{Asset:Assets/Hall/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": -0.45, "y": 0.71, "z": 0 } }
    },
    {
      "uuid": "f57df096-a51a-4c35-ae60-c64cfb136076",
      "parent": "c07a817e-45eb-4f6e-b2c4-1e68a9af7852",
      "name": "Knob",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.042 },
      "Material3D": { "material": "{{Asset:Assets/Hall/Brass.mat3d}}" },
      "Transform3D": { "position": { "x": -0.45, "y": 1.44, "z": 0 } }
    },
    {
      "uuid": "b6060dfc-66f5-473a-af04-4c99c9add2e7",
      "parent": "c07a817e-45eb-4f6e-b2c4-1e68a9af7852",
      "name": "Foot",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.13, "height": 0.05 },
      "Material3D": { "material": "{{Asset:Assets/Shared/Dark metal.mat3d}}" },
      "Transform3D": { "position": { "x": -0.45, "y": 0.025, "z": 0 } }
    },
    {
      "uuid": "da888792-f797-4e8f-9cf0-a804290251fa",
      "parent": "552438ee-fecf-4632-8622-0a270e4f4311",
      "name": "Meadow",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.7, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Meadow", "About": "Wind goes over it, and it lies down round the ball. Where the ball is, a script tells the shader", "Source": "Assets/Corners/Meadow.shader3d and Game/TellsPlace.cs", "Middle": 0.1, "Climb": 0.38 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Corners/Meadow.mat3d}}", "Value": "wind" } ],
      "changes": [ { "uuid": "10a74f0b-0903-5dc0-ae97-4e43acc25d47", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "8974fbf5-0df4-5f99-bb8b-ffb69dddb7a4", "path": "Plate/Plaque", "Label3D": { "text": "Meadow" } }, { "uuid": "6c6ec7a6-cabe-5f16-a8ff-d4577cc4d2a4", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } ] } } ]
    },
    {
      "uuid": "e4cc0659-b8ae-41af-8296-dade268faba3",
      "parent": "da888792-f797-4e8f-9cf0-a804290251fa",
      "name": "Blades",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wind.wav}}", "volume_db": -16, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.2, "max_distance": 7 },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Corners/Meadow.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Corners/Meadow.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "510eb63b-abd8-4344-9ba8-84229ac3514a",
      "parent": "da888792-f797-4e8f-9cf0-a804290251fa",
      "name": "Ground",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Shared/Disc.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Corners/Ground.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.004, "z": 0 }, "scale": { "x": 1.56, "y": 1.56, "z": 1.56 } }
    },
    {
      "uuid": "873f35cb-ad26-4209-bafc-197ab51c3ae9",
      "parent": "da888792-f797-4e8f-9cf0-a804290251fa",
      "name": "Way of the ball",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Turns", "Seconds": 11 } ]
    },
    {
      "uuid": "0207342e-c795-4b22-a5ff-130e6ad34e9e",
      "parent": "873f35cb-ad26-4209-bafc-197ab51c3ae9",
      "name": "Ball",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.11 },
      "Material3D": { "material": "{{Asset:Assets/Corners/Ball.mat3d}}" },
      "Transform3D": { "position": { "x": 0.4, "y": 0.11, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Axis": [1, 0, 0], "Seconds": -3 }, { "type": "{{Namespace}}.TellsPlace", "Material": "{{Asset:Assets/Corners/Meadow.mat3d}}", "Value": "pressed_at" } ]
    },
    {
      "uuid": "c91c56a1-466e-46dd-aa28-8122d0206697",
      "parent": "552438ee-fecf-4632-8622-0a270e4f4311",
      "name": "Waves",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.8, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Waves", "About": "Three waves added up. A script asks the same sum how high the water is, and so the boat floats", "Source": "Assets/Corners/Waves.shader3d and Game/Floats.cs", "Middle": 0.22 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Corners/Waves.mat3d}}", "Value": "wave_height" } ],
      "changes": [ { "uuid": "8f184910-0c1e-5910-b6a8-2b7ec5381bb3", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "f8cc954b-8b91-5681-a8e8-9b1f823d04cb", "path": "Plate/Plaque", "Label3D": { "text": "Waves" } }, { "uuid": "c1b34218-3662-5fb6-bd77-fcc0cf0e530c", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } ] } } ]
    },
    {
      "uuid": "5fbad377-208d-466f-89bb-0c8eed3841a1",
      "parent": "c91c56a1-466e-46dd-aa28-8122d0206697",
      "name": "Sea",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Sea.wav}}", "volume_db": -15, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.2, "max_distance": 7 },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Corners/Sea.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Corners/Waves.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.34, "z": 0 } }
    },
    {
      "uuid": "31b5e5c7-6e1e-4298-9ff1-2fe04bc65059",
      "parent": "5fbad377-208d-466f-89bb-0c8eed3841a1",
      "name": "Boat",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Corners/Boat.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Painted.mat3d}}" },
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Floats", "Water": "{{Asset:Assets/Corners/Waves.mat3d}}" } ]
    },
    {
      "uuid": "16a8c998-973e-4755-a9be-61cda6ecebbe",
      "parent": "552438ee-fecf-4632-8622-0a270e4f4311",
      "name": "Twist",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.5, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Twist", "About": "One of the shortest: the higher a corner is, the more it is turned about the middle", "Source": "Assets/Corners/Twist.shader3d", "Distance": 2.8, "Middle": 0.42 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Corners/Twist.mat3d}}", "Value": "turned" } ],
      "changes": [ { "uuid": "1b0abb72-8360-5f5f-ba57-c001ace89ae0", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "803128a1-23aa-5ee9-bea8-5bc3ecf3797d", "path": "Plate/Plaque", "Label3D": { "text": "Twist" } }, { "uuid": "863d89be-6874-5d1a-932b-f9a88135f0f3", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Corners.mat3d}}" } ] } } ]
    },
    {
      "uuid": "cf789e9c-230a-4a35-aa0c-4d594f0a393a",
      "parent": "16a8c998-973e-4755-a9be-61cda6ecebbe",
      "name": "Stack",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Corners/Bar.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Corners/Twist.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "7b4e8043-c1b7-4215-a3b2-8ab9e754e352",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Light",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": 4.5, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "1968b1d1-9e62-54c9-8bf0-48f89e9b16db", "path": "Name", "Label3D": { "text": "LIGHT" } }, { "uuid": "b9c9eeea-ed3e-55f0-8b69-316c725d6017", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } }, { "uuid": "5ebbb492-f48a-5d90-b2be-a185cfa79662", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } } ]
    },
    {
      "uuid": "c1b69986-9371-427e-a3ea-64b07ba03de5",
      "parent": "7b4e8043-c1b7-4215-a3b2-8ab9e754e352",
      "name": "Toon",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.4, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Toon", "About": "Two colours, one for the light and one for the shade, and a rim where the surface turns away", "Source": "Assets/Light/Toon.shader3d", "Middle": 0.28 }, { "type": "{{Namespace}}.WrittenOrNodes", "Thing": "77ea182e-f733-440a-b13c-4241630432dc", "Nodes": "{{Asset:Assets/Light/Toon.mtlx}}", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Told": "Now of nodes: Assets/Light/Toon.mtlx" }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Light/Toon.mat3d}}", "Value": "rim_width" } ],
      "changes": [ { "uuid": "a7b27779-eef4-510e-814f-7fe6082732a5", "path": "Plate/Plaque", "Label3D": { "text": "Toon" } }, { "uuid": "cf551776-2344-5ba6-b263-a433c632e39b", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } ] } } ]
    },
    {
      "uuid": "3e4dc3c9-abed-4de9-94ea-a801cfa45b89",
      "parent": "c1b69986-9371-427e-a3ea-64b07ba03de5",
      "name": "Keeps the nodes ready",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.02 },
      "Material3D": { "material": "{{Asset:Assets/Light/Toon.mtlx}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.15, "z": 0 } }
    },
    {
      "uuid": "77ea182e-f733-440a-b13c-4241630432dc",
      "parent": "c1b69986-9371-427e-a3ea-64b07ba03de5",
      "name": "Mushrooms",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Light/Mushrooms.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Light/Toon.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "06dd872e-6c01-46fc-9eab-6ca54a7c6285",
      "parent": "7b4e8043-c1b7-4215-a3b2-8ab9e754e352",
      "name": "Hatching",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.4, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Hatching", "About": "Paper where the light falls, and in the shade strokes of a pen, more of them the darker it is", "Source": "Assets/Light/Hatching.shader3d", "Middle": 0.16 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Light/Hatching.mat3d}}", "Value": "size" } ],
      "changes": [ { "uuid": "b9cd07db-a03c-5c7b-884b-fa799544ad42", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "b8222306-b688-5e6f-889c-40b97261ccea", "path": "Plate/Plaque", "Label3D": { "text": "Hatching" } }, { "uuid": "d1fa95cb-6136-5690-b350-d238987cb557", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } ] } } ]
    },
    {
      "uuid": "efa6ad5f-bfb1-4554-874f-a5a3744ce214",
      "parent": "06dd872e-6c01-46fc-9eab-6ca54a7c6285",
      "name": "Sheet",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.12, "y": 0.012, "z": 0.92 } },
      "Material3D": { "material": "{{Asset:Assets/Light/Hatching.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.006, "z": 0 }, "rotation": { "x": 0, "y": 0.05234, "z": 0, "w": 0.99863 } }
    },
    {
      "uuid": "00dfb54b-7e69-48fe-97d9-978c525daab2",
      "parent": "06dd872e-6c01-46fc-9eab-6ca54a7c6285",
      "name": "Ball",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.2, "segments": 64, "rings": 32 },
      "Material3D": { "material": "{{Asset:Assets/Light/Hatching.mat3d}}" },
      "Transform3D": { "position": { "x": -0.27, "y": 0.212, "z": 0.12 } }
    },
    {
      "uuid": "fb861d21-d19d-441a-b44e-7d0795a905a1",
      "parent": "06dd872e-6c01-46fc-9eab-6ca54a7c6285",
      "name": "Cone",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.18, "height": 0.52, "segments": 64 },
      "Material3D": { "material": "{{Asset:Assets/Light/Hatching.mat3d}}" },
      "Transform3D": { "position": { "x": 0.08, "y": 0.272, "z": -0.18 } }
    },
    {
      "uuid": "40e5067b-f92e-40ab-8738-90853608b85a",
      "parent": "06dd872e-6c01-46fc-9eab-6ca54a7c6285",
      "name": "Die",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.25, "y": 0.25, "z": 0.25 } },
      "Material3D": { "material": "{{Asset:Assets/Light/Hatching.mat3d}}" },
      "Transform3D": { "position": { "x": 0.32, "y": 0.137, "z": 0.14 }, "rotation": { "x": 0, "y": 0.24192, "z": 0, "w": 0.9703 } }
    },
    {
      "uuid": "2602c3fa-50a5-46c5-9148-3f416296580a",
      "parent": "7b4e8043-c1b7-4215-a3b2-8ab9e754e352",
      "name": "Pearl",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.7, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Pearl", "About": "All of its light is in one picture of a ball: which way the surface looks is a place on it", "Source": "Assets/Light/Pearl.shader3d", "Middle": 0.32 }, { "type": "{{Namespace}}.WrittenOrNodes", "Thing": "636af2ca-81aa-4128-96ed-da37537f2756", "Nodes": "{{Asset:Assets/Light/Pearl.mtlx}}", "Source": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a", "Told": "Now of nodes: Assets/Light/Pearl.mtlx" }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Light/Pearl.mat3d}}", "Value": "light" } ],
      "changes": [ { "uuid": "fc9c587a-dff2-5a55-946b-f1a722c09bca", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "75a3673a-37a8-5221-a76e-e3e934a4e6a4", "path": "Plate/Plaque", "Label3D": { "text": "Pearl" } }, { "uuid": "0fcbbc30-b504-5b49-8bc3-580aa5c46776", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } ] } } ]
    },
    {
      "uuid": "765e57e8-8ca4-4f03-846b-6c56edad1a5d",
      "parent": "2602c3fa-50a5-46c5-9148-3f416296580a",
      "name": "Keeps the nodes ready",
      "MeshInstance3D": { "cast_shadow": false },
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.02 },
      "Material3D": { "material": "{{Asset:Assets/Light/Pearl.mtlx}}" },
      "Transform3D": { "position": { "x": 0, "y": -0.15, "z": 0 } }
    },
    {
      "uuid": "636af2ca-81aa-4128-96ed-da37537f2756",
      "parent": "2602c3fa-50a5-46c5-9148-3f416296580a",
      "name": "Knot",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Light/Knot.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Light/Pearl.mat3d}}" },
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Turns", "Seconds": 24 } ]
    },
    {
      "uuid": "2cc10f66-2a62-4258-b0ef-5447da1d1354",
      "parent": "7b4e8043-c1b7-4215-a3b2-8ab9e754e352",
      "name": "Ribbed glass",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.2, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Ribbed glass", "About": "The shader says how the glass leans, rib beside rib, and the engine bends what is behind it", "Source": "Assets/Light/RibbedGlass.shader3d", "Middle": 0.36 }, { "type": "{{Namespace}}.ValueByHand", "Material": "{{Asset:Assets/Light/RibbedGlass.mat3d}}", "Value": "ribs" } ],
      "changes": [ { "uuid": "444aec78-ecf2-51ed-8d8f-88caaebfb0c2", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "6703008a-efd4-5cf1-b3d4-7f231e882e9b", "path": "Plate/Plaque", "Label3D": { "text": "Ribbed glass" } }, { "uuid": "d9f5eeb0-8345-58fb-b637-60d79270476d", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Light.mat3d}}" } ] } } ]
    },
    {
      "uuid": "23f7c2e8-4662-4f20-ac6e-d5de6b48cdc1",
      "parent": "2cc10f66-2a62-4258-b0ef-5447da1d1354",
      "name": "Frame",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Light/Frame.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Painted.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.18 } }
    },
    {
      "uuid": "18fcb0b7-df66-4001-a36e-afc9cefba168",
      "parent": "2cc10f66-2a62-4258-b0ef-5447da1d1354",
      "name": "Pane",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.8, "y": 0.8, "z": 0.016 } },
      "Material3D": { "material": "{{Asset:Assets/Light/RibbedGlass.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0.52, "z": 0.18 } }
    },
    {
      "uuid": "2ee91f76-2a62-45c3-be91-938a14f05e9c",
      "parent": "2cc10f66-2a62-4258-b0ef-5447da1d1354",
      "name": "Things behind",
      "Transform3D": { "position": { "x": 0, "y": 0.48, "z": -0.32 } },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Seconds": 14 } ]
    },
    {
      "uuid": "1d516f6f-2ef1-42e2-9efc-7d8eb309e287",
      "parent": "2ee91f76-2a62-45c3-be91-938a14f05e9c",
      "name": "Red ball",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.16 },
      "Material3D": { "material": "{{Asset:Assets/Light/Red.mat3d}}" },
      "Transform3D": { "position": { "x": 0.24, "y": -0.16, "z": 0 } }
    },
    {
      "uuid": "968f4719-1171-4f7b-832a-908fa5eec233",
      "parent": "2ee91f76-2a62-45c3-be91-938a14f05e9c",
      "name": "Golden ring",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "torus", "radius": 0.16, "tube_radius": 0.055 },
      "Material3D": { "material": "{{Asset:Assets/Light/Gold.mat3d}}" },
      "Transform3D": { "position": { "x": -0.12, "y": 0.1, "z": 0.2 }, "rotation": { "x": 0.5, "y": 0, "z": 0, "w": 0.86603 } }
    },
    {
      "uuid": "48f65810-13f4-4cb5-a8fa-96123c5510b3",
      "parent": "2ee91f76-2a62-45c3-be91-938a14f05e9c",
      "name": "Teal cone",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.17, "height": 0.42 },
      "Material3D": { "material": "{{Asset:Assets/Light/Teal.mat3d}}" },
      "Transform3D": { "position": { "x": -0.14, "y": -0.12, "z": -0.22 } }
    },
    {
      "uuid": "e7cf7b27-bf28-4334-898c-01c0f5484adf",
      "parent": "2ee91f76-2a62-45c3-be91-938a14f05e9c",
      "name": "White ball",
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.09 },
      "Material3D": { "material": "{{Asset:Assets/Light/White.mat3d}}" },
      "Transform3D": { "position": { "x": 0.14, "y": 0.2, "z": -0.1 } }
    },
    {
      "uuid": "126d4ddf-e7cc-44da-a6fc-fa8692d4ea90",
      "parent": "0575b3fc-4913-4115-9463-c5593ac30492",
      "name": "Whole picture",
      "instance": "{{Asset:scenes/lane.json}}",
      "Transform3D": { "position": { "x": 7.2, "y": 0, "z": 0 } },
      "changes": [ { "uuid": "54dd848f-059f-5377-970f-700a23c7bc7b", "path": "Name", "Label3D": { "text": "WHOLE PICTURE" } }, { "uuid": "d179f51c-f479-5165-ab8b-7800ad52f909", "path": "Line to the stands", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } }, { "uuid": "e7edb261-00cf-5608-b38b-c5ec51787471", "path": "Line from the front", "Material3D": { "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } } ]
    },
    {
      "uuid": "1085d68e-61ca-4502-8f7c-f75c654c0939",
      "parent": "126d4ddf-e7cc-44da-a6fc-fa8692d4ea90",
      "name": "Ink",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.4, "y": 0.3, "z": 4.7 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Ink", "About": "Two passes over the whole picture: one draws a line where the distance jumps, and one washes the rest", "Source": "Assets/Passes/Lines.shaderpass and Ink.shaderpass", "Middle": 0.34 }, { "type": "{{Namespace}}.PassWhileSeen", "Passes": "fb8f4198-d5d1-4296-924f-a12fcdf14d79", "Which": 0 }, { "type": "{{Namespace}}.PassWhileSeen", "Passes": "fb8f4198-d5d1-4296-924f-a12fcdf14d79", "Which": 1 }, { "type": "{{Namespace}}.ValueByHand", "Pass": "{{Asset:Assets/Passes/Lines.matpass}}", "Value": "width" } ],
      "changes": [ { "uuid": "67a76498-f633-5d11-9d3f-7986a96412f7", "path": "Plate/Plaque", "Label3D": { "text": "Ink" } }, { "uuid": "1c6e3083-9b12-5964-afb4-57e3d8b9b260", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } ] } } ]
    },
    {
      "uuid": "1995e8f4-050d-4e42-b1bf-ff89f8c96cc8",
      "parent": "1085d68e-61ca-4502-8f7c-f75c654c0939",
      "name": "Inkwell",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Passes/Inkwell.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Painted.mat3d}}" },
      "Transform3D": {}
    },
    {
      "uuid": "091e5f59-81cd-4ee9-a77d-d00f2e92c596",
      "parent": "126d4ddf-e7cc-44da-a6fc-fa8692d4ea90",
      "name": "Small pixels",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.8, "y": 0.3, "z": 1.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Small pixels", "About": "The picture is read once for each large square, and has few colours in a pattern", "Source": "Assets/Passes/Pixels.shaderpass", "Middle": 0.3 }, { "type": "{{Namespace}}.PassWhileSeen", "Passes": "fb8f4198-d5d1-4296-924f-a12fcdf14d79", "Which": 2 }, { "type": "{{Namespace}}.ValueByHand", "Pass": "{{Asset:Assets/Passes/Pixels.matpass}}", "Value": "squares" } ],
      "changes": [ { "uuid": "ebc4896c-2086-5321-8180-612d7923ab45", "path": "Plate", "Transform3D": { "scale": { "x": 1.08, "y": 1.08, "z": 1.08 } } }, { "uuid": "d24d79db-5092-51e2-be3f-a4a23bff577b", "path": "Plate/Plaque", "Label3D": { "text": "Small pixels" } }, { "uuid": "cb35f5b5-df58-52c7-9ea5-dba3a72d0919", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } ] } } ]
    },
    {
      "uuid": "6b0f20da-0658-4114-9fce-77db3bd9a121",
      "parent": "091e5f59-81cd-4ee9-a77d-d00f2e92c596",
      "name": "Duck",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Passes/Duck.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Shared/Painted.mat3d}}" },
      "Transform3D": { "rotation": { "x": 0, "y": -0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "e942c3f9-28b5-4169-bfad-d27cadd80113",
      "parent": "126d4ddf-e7cc-44da-a6fc-fa8692d4ea90",
      "name": "Television",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": 0.5, "y": 0.3, "z": -1.5 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Television", "About": "Lines, a bulging glass, colours that do not meet, and now and then a disturbance", "Source": "Assets/Passes/Television.shaderpass", "Distance": 2.4, "Middle": 0.44 }, { "type": "{{Namespace}}.PassWhileSeen", "Passes": "fb8f4198-d5d1-4296-924f-a12fcdf14d79", "Which": 3 }, { "type": "{{Namespace}}.ValueByHand", "Pass": "{{Asset:Assets/Passes/Television.matpass}}", "Value": "bulge" } ],
      "changes": [ { "uuid": "c13ec34a-9cb5-5663-9ee0-64262df8c24e", "path": "Plate", "Transform3D": { "scale": { "x": 1.22, "y": 1.22, "z": 1.22 } } }, { "uuid": "34cf0149-1573-5d99-a2f3-8562caf09f3e", "path": "Plate/Plaque", "Label3D": { "text": "Television" } }, { "uuid": "89a702e7-e71f-540c-93c7-1850654e32a2", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } ] } } ]
    },
    {
      "uuid": "2a469e63-24a4-4244-be3b-3f7b9b29d5b6",
      "parent": "e942c3f9-28b5-4169-bfad-d27cadd80113",
      "name": "Set",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Hum.wav}}", "volume_db": -24, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.2, "max_distance": 7 },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Passes/Television.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Painted", "material": "{{Asset:Assets/Shared/Glazed.mat3d}}" }, { "surface": "Screen", "material": "{{Asset:Assets/Passes/Screen.mat3d}}" } ] },
      "Transform3D": { "rotation": { "x": 0, "y": -0.10453, "z": 0, "w": 0.99452 } }
    },
    {
      "uuid": "be5a08fe-e547-4200-b035-6700ea2e3b3c",
      "parent": "126d4ddf-e7cc-44da-a6fc-fa8692d4ea90",
      "name": "Rings",
      "instance": "{{Asset:scenes/stand.json}}",
      "Transform3D": { "position": { "x": -0.3, "y": 0.3, "z": -4.6 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Rings", "About": "A pass knows where in the world each pixel is, and so rings go out over all of the hall", "Source": "Assets/Passes/Rings.shaderpass and Game/TellsPlace.cs", "Distance": 2.8, "Middle": 0.46 }, { "type": "{{Namespace}}.PassWhileSeen", "Passes": "fb8f4198-d5d1-4296-924f-a12fcdf14d79", "Which": 4 }, { "type": "{{Namespace}}.ValueByHand", "Pass": "{{Asset:Assets/Passes/Rings.matpass}}", "Value": "apart" } ],
      "changes": [ { "uuid": "e55fed8d-25bc-5933-8606-02343b6780eb", "path": "Plate", "Transform3D": { "scale": { "x": 1.36, "y": 1.36, "z": 1.36 } } }, { "uuid": "5d0a113d-809c-572e-bc78-b90d45c429e2", "path": "Plate/Plaque", "Label3D": { "text": "Rings" } }, { "uuid": "1fab55c7-0e3a-54cb-9bf6-017973b38ea1", "path": "Plinth", "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Hall/Stone.mat3d}}" }, { "surface": "Ring", "material": "{{Asset:Assets/Hall/Glow Passes.mat3d}}" } ] } } ]
    },
    {
      "uuid": "a86c5033-9a92-4e1d-a480-1b1b14ad376b",
      "parent": "be5a08fe-e547-4200-b035-6700ea2e3b3c",
      "name": "Lighthouse",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Passes/Lighthouse.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Painted", "material": "{{Asset:Assets/Shared/Painted.mat3d}}" }, { "surface": "Lamp", "material": "{{Asset:Assets/Passes/Lamp.mat3d}}" } ] },
      "Transform3D": {}
    },
    {
      "uuid": "71ce9fe8-0615-460a-84dd-b8d42fe6da38",
      "parent": "be5a08fe-e547-4200-b035-6700ea2e3b3c",
      "name": "Light of the lamp",
      "PointLight3D": { "color": { "r": 1, "g": 0.75, "b": 0.4, "a": 1 }, "intensity": 500, "range": 3, "radius": 0.08 },
      "Transform3D": { "position": { "x": 0, "y": 0.98, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.TellsPlace", "Pass": "{{Asset:Assets/Passes/Rings.matpass}}", "Value": "origin" } ]
    },
    {
      "uuid": "4d3dd90f-90df-4f3a-870a-3ba390ad3bba",
      "name": "Screen",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "CanvasLayer": {},
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    },
    {
      "uuid": "1a9ef229-6acf-4ca1-8a75-64d3ec7b2a5a",
      "parent": "4d3dd90f-90df-4f3a-870a-3ba390ad3bba",
      "name": "Shade",
      "Control": { "position": "anchored", "anchor_top": 0.7, "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "TextureRect": { "texture": "{{Asset:Assets/Hall/Shade.png}}" }
    },
    {
      "uuid": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "parent": "4d3dd90f-90df-4f3a-870a-3ba390ad3bba",
      "name": "Words",
      "Control": { "position": "anchored", "anchor_left": 0.04, "anchor_top": 1, "anchor_right": 0.96, "anchor_bottom": 1, "offset_top": -18, "offset_bottom": -18, "grow_vertical": "begin", "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "center", "separation": 1 }
    },
    {
      "uuid": "e0d9e67e-2fb4-48fc-82cb-0362acc88d2f",
      "parent": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "name": "Title",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 30, "override_font_color": true, "font_color": { "r": 1, "g": 0.97, "b": 0.9, "a": 1 } }
    },
    {
      "uuid": "767aa82c-2d3d-4794-b1a6-e48018bf9dc0",
      "parent": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "name": "About",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 19, "override_font_color": true, "font_color": { "r": 0.9, "g": 0.89, "b": 0.86, "a": 1 } }
    },
    {
      "uuid": "f4f0ff60-5ac6-4dd2-a91e-e91617066c9a",
      "parent": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "name": "Source",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 17, "override_font_color": true, "font_color": { "r": 0.55, "g": 0.85, "b": 0.85, "a": 1 } }
    },
    {
      "uuid": "f4aa6d17-2edc-47d0-b630-821b2ec743f4",
      "parent": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "name": "Value by hand",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 30 }, "mouse_filter": "ignore" },
      "BoxContainer": { "direction": "horizontal", "alignment_x": "center", "alignment_y": "center", "separation": 14 },
      "scripts": [ { "type": "{{Namespace}}.Slides", "Slider": "838509e5-4d79-41a4-b4c4-b9fd17ba4db3", "Name": "e235bf17-4cd3-4cc4-a9bf-85da807712b3", "Number": "f3815e64-4ea1-41a9-af98-87c9bd55bd6a" } ]
    },
    {
      "uuid": "e235bf17-4cd3-4cc4-a9bf-85da807712b3",
      "parent": "f4aa6d17-2edc-47d0-b630-821b2ec743f4",
      "name": "What it is",
      "Control": { "width": { "mode": "fixed", "value": 250 }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "right" },
      "ThemeOverride": { "override_font_size": true, "font_size": 17, "override_font_color": true, "font_color": { "r": 1, "g": 0.97, "b": 0.9, "a": 1 } }
    },
    {
      "uuid": "838509e5-4d79-41a4-b4c4-b9fd17ba4db3",
      "parent": "f4aa6d17-2edc-47d0-b630-821b2ec743f4",
      "name": "Slider",
      "Control": { "width": { "mode": "fixed", "value": 260 }, "height": { "mode": "fixed", "value": 14 } },
      "Slider": { "min": 0, "max": 1, "value": 0, "step": 0 },
      "connections": [ { "on": "Slider.ValueChanged", "to": "f4aa6d17-2edc-47d0-b630-821b2ec743f4", "call": "{{Namespace}}.Slides.Move", "with": { "value": { "from": "Value" } } } ]
    },
    {
      "uuid": "f3815e64-4ea1-41a9-af98-87c9bd55bd6a",
      "parent": "f4aa6d17-2edc-47d0-b630-821b2ec743f4",
      "name": "How much",
      "Control": { "width": { "mode": "fixed", "value": 250 }, "mouse_filter": "ignore" },
      "Label": { "text": "" },
      "ThemeOverride": { "override_font_size": true, "font_size": 17, "override_font_color": true, "font_color": { "r": 1, "g": 0.97, "b": 0.9, "a": 1 } }
    },
    {
      "uuid": "abf8ca09-0cc9-4131-ade7-566ef39de6d7",
      "parent": "c2ca63a0-a751-428d-ac36-b4962d8180aa",
      "name": "Keys",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 15, "override_font_color": true, "font_color": { "r": 0.68, "g": 0.7, "b": 0.74, "a": 1 } },
      "scripts": [ { "type": "{{Namespace}}.SaysKeys" } ]
    }
  ]
}
