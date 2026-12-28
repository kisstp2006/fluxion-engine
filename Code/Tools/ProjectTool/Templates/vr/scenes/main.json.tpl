{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "baf326a4-fcb0-4a66-9059-ef87e2d99d97",
      "name": "Sky",
      "Sky3D": { "cloud_coverage": 0 },
      "Environment": { "tonemap": "neutral" }
    },
    {
      "uuid": "c9f3d925-7e7f-4ab0-87f5-d3e8064a8b7c",
      "name": "Sun",
      "Transform3D": { "position": { "x": 3, "y": 6, "z": 3 }, "rotation": { "x": -0.3727, "y": 0.40319, "z": 0.18434, "w": 0.8152 } },
      "DirectionalLight3D": { "color": { "r": 1, "g": 1, "b": 1, "a": 1 }, "illuminance": 10000, "body": "sun" },
      "Shadow3D": { "max_distance": 24, "blur": 2 }
    },
    {
      "uuid": "68014b4b-e30b-43e1-94dc-6e302778694d",
      "name": "Player",
      "instance": "{{Asset:scenes/player.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 3.4 }, "interpolate": true }
    },
    {
      "uuid": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Room",
      "Transform3D": {}
    },
    {
      "uuid": "8f77447d-bb71-4504-9e25-932317cddded",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Floor",
      "Transform3D": {},
      "Material3D": { "material": "{{Asset:Assets/Floor.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "plane", "size": { "x": 12, "y": 0, "z": 12 } },
      "Collider3D": { "extents": { "x": 6, "y": 0.25, "z": 6 }, "offset": { "x": 0, "y": -0.25, "z": 0 } }
    },
    {
      "uuid": "848933df-9ba1-43e9-8dbf-9e0930c670be",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Wall ahead",
      "Transform3D": { "position": { "x": 0, "y": 1.5, "z": -6.1 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 12.4, "y": 3, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 6.2, "y": 1.5, "z": 0.1 } }
    },
    {
      "uuid": "1d1fd1e0-4030-4c17-a259-a09b9c7fd02f",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Wall behind",
      "Transform3D": { "position": { "x": 0, "y": 1.5, "z": 6.1 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 12.4, "y": 3, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 6.2, "y": 1.5, "z": 0.1 } }
    },
    {
      "uuid": "c65478ce-73eb-4145-9916-e17cc94749fb",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Wall on the left",
      "Transform3D": { "position": { "x": -6.1, "y": 1.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 3, "z": 12 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.5, "z": 6 } }
    },
    {
      "uuid": "03bf4eba-c609-49dd-9f08-eb29d2df98f9",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Wall on the right",
      "Transform3D": { "position": { "x": 6.1, "y": 1.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 3, "z": 12 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.5, "z": 6 } }
    },
    {
      "uuid": "f0d5076d-d5e2-4e83-aa91-3130b959fb68",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Platform",
      "Transform3D": { "position": { "x": 3.7, "y": 0.3, "z": -4.3 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.6, "y": 0.6, "z": 3.4 } },
      "Collider3D": { "extents": { "x": 2.3, "y": 0.3, "z": 1.7 } }
    },
    {
      "uuid": "b78100af-f6de-4c61-a0df-1333e160437c",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Upper step",
      "Transform3D": { "position": { "x": 3.7, "y": 0.2, "z": -2.4 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2, "y": 0.4, "z": 0.4 } },
      "Collider3D": { "extents": { "x": 1, "y": 0.2, "z": 0.2 } }
    },
    {
      "uuid": "57152fea-b1fd-4733-b424-548772cf8a5a",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Lower step",
      "Transform3D": { "position": { "x": 3.7, "y": 0.1, "z": -2 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2, "y": 0.2, "z": 0.4 } },
      "Collider3D": { "extents": { "x": 1, "y": 0.1, "z": 0.2 } }
    },
    {
      "uuid": "454a695f-3773-43ec-a84e-a92cb6683db3",
      "parent": "fab6e819-221f-4539-9cd1-4912d26dbeb7",
      "name": "Low wall",
      "Transform3D": { "position": { "x": -3.2, "y": 0.4, "z": -0.4 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.4, "y": 0.8, "z": 3 } },
      "Collider3D": { "extents": { "x": 0.2, "y": 0.4, "z": 1.5 } }
    },
    {
      "uuid": "a9eeac0f-33e6-4bc3-873c-deb8a9e7a498",
      "name": "Table",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 1.2 } }
    },
    {
      "uuid": "6889734c-1ae4-48fd-bf1c-7c71eaf857ce",
      "parent": "a9eeac0f-33e6-4bc3-873c-deb8a9e7a498",
      "name": "Top",
      "Transform3D": { "position": { "x": 0, "y": 0.77, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walls.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.8, "y": 0.06, "z": 0.7 } },
      "Collider3D": { "extents": { "x": 0.9, "y": 0.03, "z": 0.35 } }
    },
    {
      "uuid": "7037f54c-1fad-4674-92ab-ffee4eb2602b",
      "parent": "a9eeac0f-33e6-4bc3-873c-deb8a9e7a498",
      "name": "Left side",
      "Transform3D": { "position": { "x": -0.78, "y": 0.37, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 0.74, "z": 0.6 } },
      "Collider3D": { "extents": { "x": 0.03, "y": 0.37, "z": 0.3 } }
    },
    {
      "uuid": "c98c8a1e-7f39-41ed-9653-3fc51d62ab4e",
      "parent": "a9eeac0f-33e6-4bc3-873c-deb8a9e7a498",
      "name": "Right side",
      "Transform3D": { "position": { "x": 0.78, "y": 0.37, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Blocks.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 0.74, "z": 0.6 } },
      "Collider3D": { "extents": { "x": 0.03, "y": 0.37, "z": 0.3 } }
    },
    {
      "uuid": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Things",
      "Transform3D": {}
    },
    {
      "uuid": "8901a20d-ee63-4a65-886b-978782bdc38c",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Cube 1",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.62, "y": 0.86, "z": 1.18 }, "rotation": { "x": 0, "y": 0.06976, "z": 0, "w": 0.99756 }, "interpolate": true }
    },
    {
      "uuid": "5c33e52c-a67b-4d37-a727-3e8902996852",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Cube 2",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.47, "y": 0.86, "z": 1.2 }, "rotation": { "x": 0, "y": -0.05234, "z": 0, "w": 0.99863 }, "interpolate": true }
    },
    {
      "uuid": "b46ce9a1-a51b-4cca-adee-d10b87a58967",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Cube 3",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.54, "y": 0.98, "z": 1.19 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 }, "interpolate": true }
    },
    {
      "uuid": "220a4c15-12cb-4396-b3fe-a97450636c61",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Cube 4",
      "instance": "{{Asset:scenes/cube.json}}",
      "Transform3D": { "position": { "x": -0.26, "y": 0.86, "z": 1.3 }, "rotation": { "x": 0, "y": 0.30071, "z": 0, "w": 0.95372 }, "interpolate": true }
    },
    {
      "uuid": "1a00f636-cd62-4123-a6f0-a05a43bec0ad",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Ball",
      "Transform3D": { "position": { "x": 0.08, "y": 0.88, "z": 1.22 }, "interpolate": true },
      "Material3D": { "material": "{{Asset:Assets/Things.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 },
      "Collider3D": { "shape": "sphere", "radius": 0.08, "bounce": 0.6, "density": 200, "collision_layer": 2, "collision_mask": 3 },
      "RigidBody3D": { "angular_damp": 1 },
      "XrGrabbable3D": {}
    },
    {
      "uuid": "aae1b063-b594-4800-9063-13b18a5243d9",
      "parent": "b37d8466-709c-461b-a9d7-ffd754ad25d3",
      "name": "Torch",
      "instance": "{{Asset:scenes/torch.json}}",
      "Transform3D": { "position": { "x": 0.5, "y": 0.832, "z": 1.2 }, "rotation": { "x": 0, "y": 0.24192, "z": 0, "w": 0.9703 }, "interpolate": true }
    },
    {
      "uuid": "137a8986-256d-4f4e-bd32-265e449228b8",
      "name": "Screen",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "CanvasLayer": {},
      "scripts": [ { "type": "{{Namespace}}.MonitorScreen", "Help": "37619e16-7d63-488d-87d3-64e9b8cb3589" } ]
    },
    {
      "uuid": "37619e16-7d63-488d-87d3-64e9b8cb3589",
      "parent": "137a8986-256d-4f4e-bd32-265e449228b8",
      "name": "Help",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" }
    },
    {
      "uuid": "f617a87a-bc9f-4b2c-b42f-aaa06912f293",
      "parent": "37619e16-7d63-488d-87d3-64e9b8cb3589",
      "name": "Dot",
      "Control": { "position": "anchored", "anchor_left": 0.5, "anchor_top": 0.5, "offset_left": -4, "offset_top": -4, "width": { "mode": "fixed", "value": 8 }, "height": { "mode": "fixed", "value": 8 }, "mouse_filter": "ignore" },
      "PanelContainer": {},
      "ThemeOverride": { "override_background": true, "background": { "r": 0.05, "g": 0.12, "b": 0.14, "a": 1 }, "override_border": true, "border_width": 1, "override_corners": true, "corner_radius": 4 }
    },
    {
      "uuid": "c813fe3c-0e1e-4f1f-96af-68b3fb69e3bd",
      "parent": "37619e16-7d63-488d-87d3-64e9b8cb3589",
      "name": "Keys",
      "Control": { "position": "anchored", "anchor_left": 0.5, "anchor_top": 1, "anchor_right": 0.5, "anchor_bottom": 1, "offset_top": -20, "offset_bottom": -20, "grow_horizontal": "both", "grow_vertical": "begin", "mouse_filter": "ignore" },
      "PanelContainer": {},
      "ThemeOverride": { "override_background": true, "background": { "r": 0.05, "g": 0.12, "b": 0.14, "a": 0.72 }, "override_border": true, "border_width": 0, "override_corners": true, "corner_radius": 8, "override_padding": true, "padding": { "left": 16, "top": 8, "right": 16, "bottom": 8 } }
    },
    {
      "uuid": "d9640b4c-75fa-4d1d-a377-937b87d82cad",
      "parent": "c813fe3c-0e1e-4f1f-96af-68b3fb69e3bd",
      "name": "Words",
      "Control": { "mouse_filter": "ignore" },
      "Label": { "text": "W A S D  walk        Mouse  look        Left button  pick up, throw        Right button  light the torch        Esc  quit", "wrap": "none" },
      "ThemeOverride": { "override_font_size": true, "font_size": 16, "override_font_color": true, "font_color": { "r": 1, "g": 1, "b": 1, "a": 1 } }
    }
  ]
}
