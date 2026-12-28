{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "bfe4a16e-31e2-4a76-8cad-b07fcf929a48",
      "name": "World",
      "Environment": { "ambient_intensity": 0, "glow": true, "glow_intensity": 0.06 },
      "GlobalIllumination3D": { "reflection_distance": 60, "bounce_lights": 32 },
      "World3D": {},
      "Sky3D": { "cloud_coverage": 0.3, "cloud_scale": 2300, "cloud_quality": "high", "star_axis": { "x": 0, "y": 0.866, "z": -0.5 } }
    },
    {
      "uuid": "9b39a6ce-ab47-4617-bc69-b53297b6114e",
      "name": "Sun",
      "DirectionalLight3D": { "illuminance": 128000, "body": "sun" },
      "Shadow3D": { "max_distance": 90 },
      "Transform3D": { "rotation": { "x": -0.02067, "y": 0.92314, "z": -0.05014, "w": -0.38062 } }
    },
    {
      "uuid": "612421c4-82ca-42b9-bfb0-9db9dcb8301b",
      "name": "Land",
      "instance": "{{Asset:scenes/land.json}}",
      "Transform3D": {}
    },
    {
      "uuid": "0305c411-f18d-4826-b2c8-829409670bbb",
      "name": "House",
      "instance": "{{Asset:scenes/house.json}}",
      "Transform3D": {}
    },
    {
      "uuid": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Stands",
      "Transform3D": {}
    },
    {
      "uuid": "519c8909-8036-40ed-95d4-a0e0cad0799d",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Birdcage",
      "instance": "{{Asset:scenes/birdcage.json}}",
      "Transform3D": { "position": { "x": -9, "y": 0.6, "z": 0 } }
    },
    {
      "uuid": "835adf7d-1916-4314-8794-fd6265b6776f",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Colours",
      "instance": "{{Asset:scenes/colours.json}}",
      "Transform3D": { "position": { "x": -4.5, "y": 0.6, "z": 0 } }
    },
    {
      "uuid": "2fac17be-d8c1-4f2c-a105-a085b85b8b5b",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Window",
      "instance": "{{Asset:scenes/window.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0.6, "z": 0 } }
    },
    {
      "uuid": "a6571581-dca9-4ad1-802b-25dff30ddea3",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Nursery",
      "instance": "{{Asset:scenes/nursery.json}}",
      "Transform3D": { "position": { "x": 4.5, "y": 0.6, "z": 0 } }
    },
    {
      "uuid": "f0f76b61-7106-45e9-856c-8be2260f82d1",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Blinds",
      "instance": "{{Asset:scenes/blinds.json}}",
      "Transform3D": { "position": { "x": 9, "y": 0.6, "z": 0 } }
    },
    {
      "uuid": "c9df7907-30fb-4f90-9f5f-d6186f166fa8",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "White room",
      "instance": "{{Asset:scenes/white-room.json}}",
      "Transform3D": { "position": { "x": -9, "y": 3.6, "z": -0.9 } }
    },
    {
      "uuid": "2676cda0-086d-4d0e-b8ab-e2576454dffa",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Painted wall",
      "instance": "{{Asset:scenes/painted-wall.json}}",
      "Transform3D": { "position": { "x": -4.5, "y": 3.6, "z": -0.9 } }
    },
    {
      "uuid": "843a585f-c783-4ab3-bb0e-85967e8aaeb0",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Dressing room",
      "instance": "{{Asset:scenes/dressing-room.json}}",
      "Transform3D": { "position": { "x": 0, "y": 3.6, "z": -0.9 } }
    },
    {
      "uuid": "db2f13d1-3efc-4c98-a3c0-17b25c8a3085",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Street",
      "instance": "{{Asset:scenes/street.json}}",
      "Transform3D": { "position": { "x": 4.5, "y": 3.6, "z": -0.9 } }
    },
    {
      "uuid": "75a0383f-fffd-4e76-879a-aeaba68e09a8",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Lantern garden",
      "instance": "{{Asset:scenes/lantern-garden.json}}",
      "Transform3D": { "position": { "x": 9, "y": 3.6, "z": -0.9 } }
    },
    {
      "uuid": "e44f35a6-8377-4174-8f86-305a2925267b",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Winter garden",
      "instance": "{{Asset:scenes/winter-garden.json}}",
      "Transform3D": { "position": { "x": -9, "y": 6.6, "z": -1.8 } }
    },
    {
      "uuid": "967c8688-1232-4eca-b0e3-5fb7a5f19024",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Game of chess",
      "instance": "{{Asset:scenes/chess.json}}",
      "Transform3D": { "position": { "x": -4.5, "y": 6.6, "z": -1.8 } }
    },
    {
      "uuid": "404e6c52-b70d-44f3-89cc-5b4cd43ebd1c",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Candles",
      "instance": "{{Asset:scenes/candles.json}}",
      "Transform3D": { "position": { "x": 0, "y": 6.6, "z": -1.8 } }
    },
    {
      "uuid": "c23c8164-544d-44b0-80bf-38c114a9c544",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Carousel",
      "instance": "{{Asset:scenes/carousel.json}}",
      "Transform3D": { "position": { "x": 4.5, "y": 6.6, "z": -1.8 } }
    },
    {
      "uuid": "0fb6b7c7-adfd-414c-9a31-02375a7a0d85",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Boathouse",
      "instance": "{{Asset:scenes/boathouse.json}}",
      "Transform3D": { "position": { "x": 9, "y": 6.6, "z": -1.8 } }
    },
    {
      "uuid": "e7467924-1519-483d-ab71-975300256581",
      "parent": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd",
      "name": "Sundial",
      "Transform3D": { "position": { "x": 0, "y": 9.5, "z": -2.35 } },
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "A day in a minute", "About": "All light in the sky comes of one sun: 128 000 lx above the air. What the air does with it is blue at noon and red at evening", "Source": "scenes/main.json: the Sky 3D of the world, and the sun; the Day Passes of this stand", "Distance": 5, "Middle": 1.35, "Climb": 0.05 }, { "type": "{{Namespace}}.Comparison", "LookWith": "ec34c2c3-7b9d-4e64-bcb1-352907f642ae", "SaidWith": "The hours go by", "SaidWithout": "Five to nine, as in the rest of the house" }, { "type": "{{Namespace}}.DayPasses", "Pace": 0.28, "Sun": "9b39a6ce-ab47-4617-bc69-b53297b6114e", "Usual": 20.9 } ]
    },
    {
      "uuid": "cd0e1379-3a07-4898-9eef-661afe5a0b5f",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Sundial",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Sundial.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Paint/Stone.mat3d}}" }, { "surface": "Dial", "material": "{{Asset:Assets/Materials/Pictures/Dial.mat3d}}" }, { "surface": "Brass", "material": "{{Asset:Assets/Materials/Stuff/Brass.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.5 }, "scale": { "x": 1.2, "y": 1.2, "z": 1.2 } }
    },
    {
      "uuid": "2913f2a2-381d-4046-831a-084cc48172b5",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Bench",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bench.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Boards", "material": "{{Asset:Assets/Materials/Stuff/Oak.mat3d}}" }, { "surface": "Iron", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -2, "y": 0, "z": 0 }, "rotation": { "x": 0, "y": 0.30071, "z": 0, "w": 0.95372 } }
    },
    {
      "uuid": "74daa285-e51c-4f4f-8fc8-552146206b9e",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Tree",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Clipped tree.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Stuff/Bark.mat3d}}" }, { "surface": "Foliage", "material": "{{Asset:Assets/Materials/Stuff/Foliage.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.75, "y": 0, "z": -0.65 } }
    },
    {
      "uuid": "f38f9a8e-ab1a-46e6-a592-c6471873bf7e",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Other tree",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Clipped tree.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Clay", "material": "{{Asset:Assets/Materials/Stuff/Clay.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Stuff/Bark.mat3d}}" }, { "surface": "Foliage", "material": "{{Asset:Assets/Materials/Stuff/Foliage.mat3d}}" } ] },
      "Transform3D": { "position": { "x": -1.75, "y": 0, "z": -0.95 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "ede60ccc-56c1-47d7-a8b1-d53e670c996b",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Grasses",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Planter.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Box", "material": "{{Asset:Assets/Materials/Paint/Green.mat3d}}" }, { "surface": "Earth", "material": "{{Asset:Assets/Materials/Stuff/Earth.mat3d}}" }, { "surface": "Grass", "material": "{{Asset:Assets/Materials/Stuff/Leaf.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 1.95, "y": 0, "z": 0.35 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "ec34c2c3-7b9d-4e64-bcb1-352907f642ae",
      "parent": "e7467924-1519-483d-ab71-975300256581",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 3, "maximum_ev100": 15.5, "adapt_to_bright": 4, "adapt_to_dark": 3 }
    },
    {
      "uuid": "d5155747-ceef-4823-ab69-e524fca30129",
      "name": "Camera",
      "Camera3D": { "field_of_view": 0.62, "far": 3000, "jitter": true, "aperture": 1.4, "shutter": 0.0333 },
      "Exposure3D": { "minimum_ev100": 5.3, "maximum_ev100": 5.3, "adapt_to_bright": 4, "adapt_to_dark": 1.2 },
      "Lens3D": { "vignette": 0.25 },
      "Transform3D": { "position": { "x": 0, "y": 3.2, "z": 27.5 }, "rotation": { "x": 0.02618, "y": 0, "z": 0, "w": 0.99966 } },
      "scripts": [ { "type": "{{Namespace}}.TourCamera", "Stands": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd", "First": "519c8909-8036-40ed-95d4-a0e0cad0799d", "Title": "05aeee72-112d-4379-8532-a0e2df1d6b22", "About": "4d5c4519-0aa4-4900-93fe-f09e2741d188", "Source": "3b3a0210-7d85-4570-bd5f-9839280f3cd1", "Overview": "Light and Picture", "Distance": 5, "Farthest": 1.25, "Middle": 0.9, "Climb": 0.085, "MostTurn": 0.75, "MostClimb": 0.6, "Quickness": 4 }, { "type": "{{Namespace}}.Compares", "Stands": "53225aa5-0531-41c2-a6d8-d0ab89cd7efd", "Surroundings": "bfe4a16e-31e2-4a76-8cad-b07fcf929a48", "Words": "a99c67dc-2fb2-4a6c-827f-f563169f2c41" } ]
    },
    {
      "uuid": "aa4775c7-6481-4fdd-8480-62f59183aada",
      "name": "Screen",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "CanvasLayer": {},
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    },
    {
      "uuid": "22fc06ee-e8f6-4585-871a-e1b4e7e8da5a",
      "parent": "aa4775c7-6481-4fdd-8480-62f59183aada",
      "name": "Shade",
      "Control": { "position": "anchored", "anchor_top": 0.64, "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "TextureRect": { "texture": "{{Asset:Assets/Pictures/Shade.png}}" }
    },
    {
      "uuid": "c32069c9-9487-436c-b2a2-c3dddb117fd8",
      "parent": "aa4775c7-6481-4fdd-8480-62f59183aada",
      "name": "Words",
      "Control": { "position": "anchored", "anchor_left": 0.04, "anchor_top": 1, "anchor_right": 0.96, "anchor_bottom": 1, "offset_top": -18, "offset_bottom": -18, "grow_vertical": "begin", "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "center", "separation": 1 }
    },
    {
      "uuid": "05aeee72-112d-4379-8532-a0e2df1d6b22",
      "parent": "c32069c9-9487-436c-b2a2-c3dddb117fd8",
      "name": "Title",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 30, "override_font_color": true, "font_color": { "r": 1, "g": 0.97, "b": 0.9, "a": 1 } }
    },
    {
      "uuid": "4d5c4519-0aa4-4900-93fe-f09e2741d188",
      "parent": "c32069c9-9487-436c-b2a2-c3dddb117fd8",
      "name": "About",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 18, "override_font_color": true, "font_color": { "r": 0.9, "g": 0.89, "b": 0.86, "a": 1 } }
    },
    {
      "uuid": "a99c67dc-2fb2-4a6c-827f-f563169f2c41",
      "parent": "c32069c9-9487-436c-b2a2-c3dddb117fd8",
      "name": "With or without",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 18, "override_font_color": true, "font_color": { "r": 1, "g": 0.78, "b": 0.45, "a": 1 } }
    },
    {
      "uuid": "3b3a0210-7d85-4570-bd5f-9839280f3cd1",
      "parent": "c32069c9-9487-436c-b2a2-c3dddb117fd8",
      "name": "Source",
      "Control": { "width": { "mode": "grow" }, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center" },
      "ThemeOverride": { "override_font_size": true, "font_size": 14, "override_font_color": true, "font_color": { "r": 0.62, "g": 0.72, "b": 0.8, "a": 1 } }
    }
  ]
}
