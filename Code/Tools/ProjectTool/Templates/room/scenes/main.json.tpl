{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "db34da14-c3df-4cde-a2e5-ee2d686f3a58",
      "name": "Sky",
      "Environment": { "ambient_intensity": 1, "tonemap": "agx", "glow": true, "glow_intensity": 0.05, "temperature": -0.12, "saturation": 0.92 },
      "Sky3D": { "cloud_coverage": 0.3, "cloud_shadows": 0 },
      "GlobalIllumination3D": { "intensity": 1.25 }
    },
    {
      "uuid": "86755665-5cf4-4c7e-a39f-1815755783cd",
      "name": "Sun",
      "Transform3D": { "position": { "x": -6, "y": 8, "z": -12 }, "rotation": { "x": 0.05648, "y": 0.94349, "z": 0.22651, "w": -0.23524 } },
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.9, "b": 0.76, "a": 1 }, "illuminance": 3000, "body": "sun" },
      "Shadow3D": { "cascades": 4, "max_distance": 14, "blur": 1.5, "contact_length": 0 }
    },
    {
      "uuid": "605b297b-0d55-4c7a-a9fe-cb625f579dc2",
      "name": "Player",
      "Transform3D": { "position": { "x": -2.7, "y": 0, "z": 1.9 }, "rotation": { "x": 0, "y": -0.43837, "z": 0, "w": 0.89879 }, "interpolate": true },
      "groups": ["player"],
      "CharacterBody3D": { "max_step_height": 0.2 },
      "Collider3D": { "shape": "capsule", "radius": 0.28, "height": 1.75, "offset": { "x": 0, "y": 0.875, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Walker", "Eyes": "a123654b-c757-4297-aa5c-7ad6b99eb0d0" } ],
      "connections": [ { "on": "Walker.Stepped", "to": "75cf95fd-2372-4126-a404-14317e9b41be", "call": "{{Namespace}}.RandomSound.Play", "with": { "isLoud": { "from": "IsRunning" } } } ]
    },
    {
      "uuid": "a123654b-c757-4297-aa5c-7ad6b99eb0d0",
      "parent": "605b297b-0d55-4c7a-a9fe-cb625f579dc2",
      "name": "Eyes",
      "Transform3D": { "position": { "x": 0, "y": 1.62, "z": 0 } },
      "Camera3D": { "field_of_view": 1.18682, "far": 300, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 6.4, "local": false },
      "AudioListener3D": {},
      "RayCast3D": { "target": { "x": 0, "y": 0, "z": -2.1 } },
      "scripts": [ { "type": "{{Namespace}}.Hands", "Prompt": "d25d1c39-06a4-4805-a02e-c0a9086a3176" } ]
    },
    {
      "uuid": "75cf95fd-2372-4126-a404-14317e9b41be",
      "parent": "605b297b-0d55-4c7a-a9fe-cb625f579dc2",
      "name": "Steps",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.RandomSound" } ]
    },
    {
      "uuid": "3391de07-d05f-4a56-a90a-21408a3238c1",
      "parent": "75cf95fd-2372-4126-a404-14317e9b41be",
      "name": "Step 1",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step1.wav}}", "volume_db": -14 }
    },
    {
      "uuid": "c9c9ce1f-629a-4a3d-aa97-64384f214622",
      "parent": "75cf95fd-2372-4126-a404-14317e9b41be",
      "name": "Step 2",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step2.wav}}", "volume_db": -14 }
    },
    {
      "uuid": "c2070436-fa74-4d28-a2da-ef7d337c0cf2",
      "parent": "75cf95fd-2372-4126-a404-14317e9b41be",
      "name": "Step 3",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step3.wav}}", "volume_db": -14 }
    },
    {
      "uuid": "fb848891-5c08-4302-a3d5-caa6d3860a6c",
      "parent": "75cf95fd-2372-4126-a404-14317e9b41be",
      "name": "Step 4",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step4.wav}}", "volume_db": -14 }
    },
    {
      "uuid": "1874b41b-af43-4d68-aca3-db4623b20e0f",
      "name": "Screen",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "CanvasLayer": {},
      "scripts": [ { "type": "{{Namespace}}.Quit" } ]
    },
    {
      "uuid": "7cbe4e22-7843-477c-a437-8938d523c8e4",
      "parent": "1874b41b-af43-4d68-aca3-db4623b20e0f",
      "name": "Dot",
      "Control": { "position": "anchored", "anchor_left": 0.5, "anchor_top": 0.5, "offset_left": -2, "offset_top": -2, "width": { "mode": "fixed", "value": 4 }, "height": { "mode": "fixed", "value": 4 }, "mouse_filter": "ignore" },
      "PanelContainer": {},
      "ThemeOverride": { "override_background": true, "background": { "r": 1, "g": 1, "b": 1, "a": 0.75 }, "override_corners": true, "corner_radius": 2 }
    },
    {
      "uuid": "d25d1c39-06a4-4805-a02e-c0a9086a3176",
      "parent": "1874b41b-af43-4d68-aca3-db4623b20e0f",
      "name": "Prompt",
      "Control": { "position": "anchored", "anchor_top": 0.62, "anchor_right": 1, "anchor_bottom": 0.7, "mouse_filter": "ignore" },
      "Label": { "text": "", "horizontal_alignment": "center", "outline_width": 3, "outline_color": { "r": 0, "g": 0, "b": 0, "a": 0.6 } },
      "ThemeOverride": { "override_font_size": true, "font_size": 20, "override_font_color": true, "font_color": { "r": 1, "g": 0.97, "b": 0.9, "a": 1 } }
    },
    {
      "uuid": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Room",
      "Transform3D": {}
    },
    {
      "uuid": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Floor",
      "Transform3D": {},
      "Collider3D": { "extents": { "x": 4.1, "y": 0.1, "z": 3.1 }, "offset": { "x": 0, "y": -0.1, "z": 0 } }
    },
    {
      "uuid": "bd8b222a-3aa4-4542-a2a2-9adc60e31aad",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Seams",
      "Transform3D": { "position": { "x": 0, "y": -0.011, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.2, "y": 0.02, "z": 6.2 } }
    },
    {
      "uuid": "d5081319-95b7-4953-a2ff-41d460e0ef8e",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 1",
      "Transform3D": { "position": { "x": -2.6, "y": -0.01, "z": -2.8 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.994, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "92630a8f-075d-4650-a515-f796044a3f7a",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 2",
      "Transform3D": { "position": { "x": 1.5, "y": -0.01, "z": -2.8 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.194, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "e70a284d-c071-4676-a355-cbe5e97c7114",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 3",
      "Transform3D": { "position": { "x": -1.35, "y": -0.01, "z": -2.4 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.494, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "ceeb46a1-a0d6-408c-a34e-5e90bbe13099",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 4",
      "Transform3D": { "position": { "x": 2.75, "y": -0.01, "z": -2.4 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.694, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "de87dde0-0c40-4a1b-a0d1-1b8603230207",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 5",
      "Transform3D": { "position": { "x": -1.95, "y": -0.01, "z": -2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.294, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "bd2708c4-44e9-4edf-a04f-56ca774edbb3",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 6",
      "Transform3D": { "position": { "x": 2.15, "y": -0.01, "z": -2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.894, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "8288e764-14a8-4682-a7d3-308a205778b2",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 7",
      "Transform3D": { "position": { "x": -3.05, "y": -0.01, "z": -1.6 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "6652cb60-b58a-42b1-a45b-8783943310ac",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 8",
      "Transform3D": { "position": { "x": 1.05, "y": -0.01, "z": -1.6 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 6.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "ea736d4e-8465-4c18-a336-2e657b7aeb9f",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 9",
      "Transform3D": { "position": { "x": -1, "y": -0.01, "z": -1.2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 6.194, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "9cc59d73-da22-4bb0-a11a-0a3022de4f29",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 10",
      "Transform3D": { "position": { "x": 3.1, "y": -0.01, "z": -1.2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.994, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "033ec19b-b94a-49d4-ad9d-e1f8f14adb54",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 11",
      "Transform3D": { "position": { "x": -2.25, "y": -0.01, "z": -0.8 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.694, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "14ad7689-8d42-415f-a005-9ec18d0b4561",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 12",
      "Transform3D": { "position": { "x": 1.85, "y": -0.01, "z": -0.8 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.494, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "320b8c75-95c9-4513-a384-9322b62b1b36",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 13",
      "Transform3D": { "position": { "x": -1.55, "y": -0.01, "z": -0.4 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "bebb8f87-0422-4132-aefe-5c7d66670c82",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 14",
      "Transform3D": { "position": { "x": 2.55, "y": -0.01, "z": -0.4 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "3e1d4dbd-d470-4525-a2f5-10d43258d362",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 15",
      "Transform3D": { "position": { "x": -2.6, "y": -0.01, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.994, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "2b94fbc8-0924-4176-abe3-2a84d3f8db68",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 16",
      "Transform3D": { "position": { "x": 1.5, "y": -0.01, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.194, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "7b8d6319-60c0-49ff-ad1e-dd6f47178acc",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 17",
      "Transform3D": { "position": { "x": -1.35, "y": -0.01, "z": 0.4 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.494, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "c349b6cd-6305-4a22-a950-d983faddb1ad",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 18",
      "Transform3D": { "position": { "x": 2.75, "y": -0.01, "z": 0.4 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.694, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "252642a2-115f-40e3-a911-a084ccb94274",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 19",
      "Transform3D": { "position": { "x": -1.95, "y": -0.01, "z": 0.8 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.294, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "bc7962a3-5e51-408c-a1ae-bcf561f943e0",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 20",
      "Transform3D": { "position": { "x": 2.15, "y": -0.01, "z": 0.8 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.894, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "17d58709-512a-47a0-ada2-7f8e227b1e27",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 21",
      "Transform3D": { "position": { "x": -3.05, "y": -0.01, "z": 1.2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "9b23fd18-2f01-461a-a991-2064c8f11394",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 22",
      "Transform3D": { "position": { "x": 1.05, "y": -0.01, "z": 1.2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 6.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "089c0cd7-431d-4953-ae90-279a654ddb5c",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 23",
      "Transform3D": { "position": { "x": -1, "y": -0.01, "z": 1.6 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 6.194, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "202e77e5-7e5a-4434-a376-1f8b4c696877",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 24",
      "Transform3D": { "position": { "x": 3.1, "y": -0.01, "z": 1.6 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.994, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "c0103131-29d8-482b-a2e5-feb69a857951",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 25",
      "Transform3D": { "position": { "x": -2.25, "y": -0.01, "z": 2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.694, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "bf7dd414-3849-4ec5-aa32-d9bd39cba6f9",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 26",
      "Transform3D": { "position": { "x": 1.85, "y": -0.01, "z": 2 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.494, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "f7828843-cddc-4f85-a3d3-d6ba47cbac49",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 27",
      "Transform3D": { "position": { "x": -1.55, "y": -0.01, "z": 2.4 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "6def4698-ccbf-48e9-a975-811c668e9fd1",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 28",
      "Transform3D": { "position": { "x": 2.55, "y": -0.01, "z": 2.4 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 3.094, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "269f434c-9848-4a96-a6ed-fbedd030bcf4",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 29",
      "Transform3D": { "position": { "x": -2.6, "y": -0.01, "z": 2.8 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.994, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "79fd5743-e4cd-45e7-a4f0-2b9c1c6d4ad8",
      "parent": "188a2a8c-166f-4300-a19d-7298ba9ebe9e",
      "name": "Board 30",
      "Transform3D": { "position": { "x": 1.5, "y": -0.01, "z": 2.8 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 5.194, "y": 0.02, "z": 0.394 } }
    },
    {
      "uuid": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Walls",
      "Transform3D": {}
    },
    {
      "uuid": "2af9c89a-1367-4ceb-ac73-a024bafa37a4",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "North, left",
      "Transform3D": { "position": { "x": -3.2, "y": 1.4, "z": -3.1 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2, "y": 2.8, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 1, "y": 1.4, "z": 0.1 } }
    },
    {
      "uuid": "4d1f64ab-421e-4371-a35e-573ef1fc72c9",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "North, right",
      "Transform3D": { "position": { "x": 2.2, "y": 1.4, "z": -3.1 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4, "y": 2.8, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 2, "y": 1.4, "z": 0.1 } }
    },
    {
      "uuid": "cc0ffdcd-22ac-4611-a2b1-0af745522353",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "North, below",
      "Transform3D": { "position": { "x": -1, "y": 0.5, "z": -3.1 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.4, "y": 1, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 1.2, "y": 0.5, "z": 0.1 } }
    },
    {
      "uuid": "2be6d0f1-8ecd-49a8-acd8-0af99867d2b6",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "North, above",
      "Transform3D": { "position": { "x": -1, "y": 2.5, "z": -3.1 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.4, "y": 0.6, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 1.2, "y": 0.3, "z": 0.1 } }
    },
    {
      "uuid": "a9dcb1b5-f8fa-4082-addb-9a2eee13472e",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "South",
      "Transform3D": { "position": { "x": 0, "y": 1.4, "z": 3.1 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8.4, "y": 2.8, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 4.2, "y": 1.4, "z": 0.1 } }
    },
    {
      "uuid": "c66dfcf8-a5af-481f-afb3-4c07cc0adcd2",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "West",
      "Transform3D": { "position": { "x": -4.1, "y": 1.4, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 2.8, "z": 6 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.4, "z": 3 } }
    },
    {
      "uuid": "4bb95012-ae6b-46f3-aa59-d3bfcbc9e37d",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "East, left",
      "Transform3D": { "position": { "x": 4.1, "y": 1.4, "z": -1.75 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 2.8, "z": 2.5 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.4, "z": 1.25 } }
    },
    {
      "uuid": "a67ced80-f0b0-4ace-a476-0356f4ef4b90",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "East, right",
      "Transform3D": { "position": { "x": 4.1, "y": 1.4, "z": 1.75 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 2.8, "z": 2.5 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.4, "z": 1.25 } }
    },
    {
      "uuid": "2f110929-d6d4-41cb-a4a4-dc9a07e99fe9",
      "parent": "9c3b0dab-72ea-4009-a333-2b409060e16b",
      "name": "East, above",
      "Transform3D": { "position": { "x": 4.1, "y": 2.45, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Plaster.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 0.7, "z": 1 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 0.35, "z": 0.5 } }
    },
    {
      "uuid": "276511bc-9cc0-4b34-a4f9-0303b4b9e9ec",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Ceiling",
      "Transform3D": { "position": { "x": 2, "y": 2.9, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Ceiling.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 12.6, "y": 0.2, "z": 6.4 } },
      "Collider3D": { "extents": { "x": 6.3, "y": 0.1, "z": 3.2 } }
    },
    {
      "uuid": "b7c97fc2-972b-411d-a31a-e2e597b41f88",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Beam 1",
      "Transform3D": { "position": { "x": -2.4, "y": 2.72, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 0.16, "z": 6 } }
    },
    {
      "uuid": "ae62dbb7-a3f5-4d24-a540-1599f717590f",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Beam 2",
      "Transform3D": { "position": { "x": -0.8, "y": 2.72, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 0.16, "z": 6 } }
    },
    {
      "uuid": "23ae2072-2e85-4979-ab10-2970ba5955a4",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Beam 3",
      "Transform3D": { "position": { "x": 0.8, "y": 2.72, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 0.16, "z": 6 } }
    },
    {
      "uuid": "47e6cc18-e9ae-4b8d-aed7-fde3f1d2bf25",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Beam 4",
      "Transform3D": { "position": { "x": 2.4, "y": 2.72, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.16, "y": 0.16, "z": 6 } }
    },
    {
      "uuid": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "parent": "12844c0d-7613-4dbb-a5c0-30738a5bc713",
      "name": "Panelling",
      "Transform3D": {}
    },
    {
      "uuid": "8bef56c3-af74-4cc1-a459-04c172404312",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "North",
      "Transform3D": { "position": { "x": 0, "y": 0.47, "z": -2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.94, "z": 0.03 } }
    },
    {
      "uuid": "20d2f608-466d-45aa-a806-c22fa82d86fd",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "North rail",
      "Transform3D": { "position": { "x": 0, "y": 0.96, "z": -2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.04, "z": 0.06 } }
    },
    {
      "uuid": "ce892bc1-9691-4705-a65b-a95da974c15c",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "North skirting",
      "Transform3D": { "position": { "x": 0, "y": 0.06, "z": -2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.12, "z": 0.05 } }
    },
    {
      "uuid": "72772d0f-8124-4e87-a078-0afca10f5ddd",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "South",
      "Transform3D": { "position": { "x": 0, "y": 0.47, "z": 2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.94, "z": 0.03 } }
    },
    {
      "uuid": "b7ad465a-7bda-47a5-a902-3084a3da6eca",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "South rail",
      "Transform3D": { "position": { "x": 0, "y": 0.96, "z": 2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.04, "z": 0.06 } }
    },
    {
      "uuid": "71fa32e8-5a82-4a9b-a4f0-5a50aa43088b",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "South skirting",
      "Transform3D": { "position": { "x": 0, "y": 0.06, "z": 2.985 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 8, "y": 0.12, "z": 0.05 } }
    },
    {
      "uuid": "8825eda5-d6b3-45a3-a719-c5d4572a436f",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "West",
      "Transform3D": { "position": { "x": -3.985, "y": 0.47, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 0.94, "z": 6 } }
    },
    {
      "uuid": "22f3e48c-47e6-450d-a79d-bd53e2072114",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "West rail",
      "Transform3D": { "position": { "x": -3.985, "y": 0.96, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 0.04, "z": 6 } }
    },
    {
      "uuid": "aa5ecca9-b7a8-4217-a740-76649752d80f",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "West skirting",
      "Transform3D": { "position": { "x": -3.985, "y": 0.06, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.12, "z": 6 } }
    },
    {
      "uuid": "44ceca90-05e5-457d-a0cb-1dfda958f95c",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, left",
      "Transform3D": { "position": { "x": 3.985, "y": 0.47, "z": -1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 0.94, "z": 2.44 } }
    },
    {
      "uuid": "8feb7f11-1fab-4ea3-a6aa-a6746e3a6d05",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, left rail",
      "Transform3D": { "position": { "x": 3.985, "y": 0.96, "z": -1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 0.04, "z": 2.44 } }
    },
    {
      "uuid": "f581b2ce-8e02-4c4d-aca9-b73640e3cde8",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, left skirting",
      "Transform3D": { "position": { "x": 3.985, "y": 0.06, "z": -1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.12, "z": 2.44 } }
    },
    {
      "uuid": "f42675b2-3007-4d1b-ac7b-b586043150d4",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, right",
      "Transform3D": { "position": { "x": 3.985, "y": 0.47, "z": 1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 0.94, "z": 2.44 } }
    },
    {
      "uuid": "ea289b6d-b785-4f4a-a081-609b71f96b02",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, right rail",
      "Transform3D": { "position": { "x": 3.985, "y": 0.96, "z": 1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 0.04, "z": 2.44 } }
    },
    {
      "uuid": "0e775e3d-b3c8-4de4-a221-cd3bdaa1c473",
      "parent": "63770a43-123c-42fb-a665-0cbe4291a4d5",
      "name": "East, right skirting",
      "Transform3D": { "position": { "x": 3.985, "y": 0.06, "z": 1.78 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.12, "z": 2.44 } }
    },
    {
      "uuid": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Window",
      "Transform3D": { "position": { "x": -1, "y": 1.6, "z": -3.1 } }
    },
    {
      "uuid": "741ab02d-1740-4e17-a3d1-195d72789e7d",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Sill",
      "Transform3D": { "position": { "x": 0, "y": -0.6, "z": 0.08 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.6, "y": 0.05, "z": 0.36 } }
    },
    {
      "uuid": "fc6d6a7f-0433-4016-a77b-2e93a50cad23",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Top",
      "Transform3D": { "position": { "x": 0, "y": 0.57, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.4, "y": 0.06, "z": 0.12 } }
    },
    {
      "uuid": "e1fde2ea-ad3d-4e18-a855-3533b3338461",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Bottom",
      "Transform3D": { "position": { "x": 0, "y": -0.55, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.4, "y": 0.06, "z": 0.12 } }
    },
    {
      "uuid": "5fe28cb8-3bfe-4418-a210-28326bde5888",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Left",
      "Transform3D": { "position": { "x": -1.17, "y": 0, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 1.08, "z": 0.12 } }
    },
    {
      "uuid": "fa681d41-9a47-4da3-a41f-81db9167fc07",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Right",
      "Transform3D": { "position": { "x": 1.17, "y": 0, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.06, "y": 1.08, "z": 0.12 } }
    },
    {
      "uuid": "7381717c-c40a-437c-a9ae-8b58134912db",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Post 1",
      "Transform3D": { "position": { "x": -0.4, "y": 0, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.08, "z": 0.07 } }
    },
    {
      "uuid": "5f0ea55b-4537-4668-a212-c7f3b86381e1",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Post 2",
      "Transform3D": { "position": { "x": 0.4, "y": 0, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.08, "z": 0.07 } }
    },
    {
      "uuid": "76936282-1cbb-4c5d-aecd-dd5f33ec4350",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Bar",
      "Transform3D": { "position": { "x": 0, "y": 0.17, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.28, "y": 0.035, "z": 0.05 } }
    },
    {
      "uuid": "faa2ce3b-474e-4fad-a6de-f9705244815a",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Pane",
      "Transform3D": {},
      "Collider3D": { "extents": { "x": 1.2, "y": 0.6, "z": 0.03 } }
    },
    {
      "uuid": "035f77bd-cc87-4498-a091-c1d47d843327",
      "parent": "a843d284-434b-48cf-ae1a-e608e8394abd",
      "name": "Air outside",
      "Transform3D": { "position": { "x": 0, "y": 0.2, "z": -0.4 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Air.wav}}", "volume_db": -14, "autoplay": true, "loop": true },
      "AudioSpatial3D": { "unit_size": 1.5 }
    },
    {
      "uuid": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Outside",
      "Transform3D": {}
    },
    {
      "uuid": "d88bae06-ea08-448c-ad98-6bf25ca8b549",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Meadow",
      "Transform3D": { "position": { "x": 0, "y": -0.6, "z": -32 } },
      "Material3D": { "material": "{{Asset:Assets/Grass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 90, "y": 0.1, "z": 56 } }
    },
    {
      "uuid": "8263a0b0-7876-4371-a6cb-9c670b45f234",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 1",
      "Transform3D": { "position": { "x": -9, "y": -0.55, "z": -17 } }
    },
    {
      "uuid": "80a6dba0-2086-47bf-abf8-e71031bd4d40",
      "parent": "8263a0b0-7876-4371-a6cb-9c670b45f234",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "c8dd3c94-381b-4339-abe4-4952c04c5218",
      "parent": "8263a0b0-7876-4371-a6cb-9c670b45f234",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 1.72, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.088, "height": 2.04 }
    },
    {
      "uuid": "fa7a09f4-c80e-487b-a76b-4c5b21861210",
      "parent": "8263a0b0-7876-4371-a6cb-9c670b45f234",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 2.808, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.782, "height": 1.7 }
    },
    {
      "uuid": "48f639a5-a2ab-4a6d-a709-15c97a80db5b",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 2",
      "Transform3D": { "position": { "x": -5.5, "y": -0.55, "z": -21 } }
    },
    {
      "uuid": "8ebd2ddf-7728-4a93-ac11-759c32c79ebe",
      "parent": "48f639a5-a2ab-4a6d-a709-15c97a80db5b",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "beaf2398-1ccd-424f-a959-4255c23a948a",
      "parent": "48f639a5-a2ab-4a6d-a709-15c97a80db5b",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 2.02, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.408, "height": 2.64 }
    },
    {
      "uuid": "cc1d2110-e754-4647-a1c9-ca9e76a1083c",
      "parent": "48f639a5-a2ab-4a6d-a709-15c97a80db5b",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 3.428, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.012, "height": 2.2 }
    },
    {
      "uuid": "4f3945dd-2267-4b56-ad06-a6037a53268d",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 3",
      "Transform3D": { "position": { "x": -1.8, "y": -0.55, "z": -24 } }
    },
    {
      "uuid": "51f52e6c-22ac-4e8f-a737-8daa51eee0b2",
      "parent": "4f3945dd-2267-4b56-ad06-a6037a53268d",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "a7278c00-bbd0-4e56-a504-f7392df1a6bc",
      "parent": "4f3945dd-2267-4b56-ad06-a6037a53268d",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 1.84, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.216, "height": 2.28 }
    },
    {
      "uuid": "adaed4c3-c329-4163-a559-4a74ddf74ca5",
      "parent": "4f3945dd-2267-4b56-ad06-a6037a53268d",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 3.056, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.874, "height": 1.9 }
    },
    {
      "uuid": "c41ec96f-3819-4db9-a0d1-7deb0dd8ee63",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 4",
      "Transform3D": { "position": { "x": 2.6, "y": -0.55, "z": -19 } }
    },
    {
      "uuid": "4ef3a2b8-0b36-481f-a54b-dc1a9918db27",
      "parent": "c41ec96f-3819-4db9-a0d1-7deb0dd8ee63",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "27b29cf2-0501-4659-a6f5-e8a412854685",
      "parent": "c41ec96f-3819-4db9-a0d1-7deb0dd8ee63",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 1.66, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.024, "height": 1.92 }
    },
    {
      "uuid": "8b9ae40e-9298-4272-a8e1-eb7793f02fa5",
      "parent": "c41ec96f-3819-4db9-a0d1-7deb0dd8ee63",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 2.684, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.736, "height": 1.6 }
    },
    {
      "uuid": "057c9514-ea11-4226-af23-d9841c46f3b0",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 5",
      "Transform3D": { "position": { "x": 6.5, "y": -0.55, "z": -23 } }
    },
    {
      "uuid": "26367593-4130-4c79-ab3f-6d967a561eef",
      "parent": "057c9514-ea11-4226-af23-d9841c46f3b0",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "e5c46205-336e-4a14-a150-26d4dbfeb448",
      "parent": "057c9514-ea11-4226-af23-d9841c46f3b0",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 2.08, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.472, "height": 2.76 }
    },
    {
      "uuid": "d89f2b3d-dbc9-4353-a225-1f2f96f2a89a",
      "parent": "057c9514-ea11-4226-af23-d9841c46f3b0",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 3.552, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.058, "height": 2.3 }
    },
    {
      "uuid": "4a6784cf-d3bd-46f4-a945-88c6458650b8",
      "parent": "29d0410e-9830-4208-a42d-f92726c0cda2",
      "name": "Tree 6",
      "Transform3D": { "position": { "x": 11, "y": -0.55, "z": -18 } }
    },
    {
      "uuid": "87f3f8aa-4d50-4ad5-a92f-0437dfe5b6aa",
      "parent": "4a6784cf-d3bd-46f4-a945-88c6458650b8",
      "name": "Trunk",
      "Transform3D": { "position": { "x": 0, "y": 0.5, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.14, "height": 1 }
    },
    {
      "uuid": "57822baa-5242-442d-a9e1-1c75859a9763",
      "parent": "4a6784cf-d3bd-46f4-a945-88c6458650b8",
      "name": "Lower leaves",
      "Transform3D": { "position": { "x": 0, "y": 1.78, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 1.152, "height": 2.16 }
    },
    {
      "uuid": "1d79742f-f3a6-4aa6-ae67-c3fb97b17b89",
      "parent": "4a6784cf-d3bd-46f4-a945-88c6458650b8",
      "name": "Upper leaves",
      "Transform3D": { "position": { "x": 0, "y": 2.932, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Leaves.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cone", "radius": 0.828, "height": 1.8 }
    },
    {
      "uuid": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Door frame",
      "Transform3D": { "position": { "x": 4.1, "y": 0, "z": 0 } }
    },
    {
      "uuid": "b01e3a6b-387a-4dff-a045-9ce26a636693",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Left post",
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": -0.53 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.27, "y": 2.1, "z": 0.06 } }
    },
    {
      "uuid": "68812fa0-9ec8-457b-a1d5-d4c59da9bd0e",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Right post",
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": 0.53 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.27, "y": 2.1, "z": 0.06 } }
    },
    {
      "uuid": "d7409602-9249-462c-a48d-b008b0478241",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Lintel",
      "Transform3D": { "position": { "x": 0, "y": 2.13, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.27, "y": 0.06, "z": 1.12 } }
    },
    {
      "uuid": "cac48949-10bf-4027-add0-aaf6920b39f5",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Threshold",
      "Transform3D": { "position": { "x": 0, "y": -0.004, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.27, "y": 0.02, "z": 1.12 } }
    },
    {
      "uuid": "3a4c0f0e-52cc-4d0f-9a5e-0a1b86c2f7d1",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Left stop",
      "Transform3D": { "position": { "x": 0.07, "y": 1.035, "z": -0.49 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 2.07, "z": 0.04 } }
    },
    {
      "uuid": "c81b7a35-6e0b-4be2-8f43-5d9de1a07b62",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Right stop",
      "Transform3D": { "position": { "x": 0.07, "y": 1.035, "z": 0.49 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 2.07, "z": 0.04 } }
    },
    {
      "uuid": "e5f2d964-1b7d-4a96-b0c8-72f43c1e98a3",
      "parent": "7d58a20a-6284-4314-a3bf-b30018d8e7a3",
      "name": "Upper stop",
      "Transform3D": { "position": { "x": 0.07, "y": 2.09, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.03, "y": 0.04, "z": 1 } }
    },
    {
      "uuid": "13609c75-3e56-4fb7-ae36-a94e2a60de37",
      "name": "Door",
      "Transform3D": { "position": { "x": 4.21, "y": 0, "z": -0.49 }, "rotation": { "x": 0, "y": 0, "z": 0, "w": 1 }, "interpolate": true },
      "RigidBody3D": { "type": "kinematic" },
      "scripts": [
        { "type": "{{Namespace}}.Usable", "Text": "Open or close the door" },
        { "type": "{{Namespace}}.Door", "MovingSound": "de8de8b2-cc81-48a6-a0d1-f242eead179e", "ShutSound": "f45bdef5-3161-4941-a7f5-b3204d306add" }
      ],
      "connections": [ { "on": "Usable.Used", "call": "{{Namespace}}.Door.Toggle" } ]
    },
    {
      "uuid": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "parent": "13609c75-3e56-4fb7-ae36-a94e2a60de37",
      "name": "Leaf",
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": 0.49 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 2.07, "z": 0.97 } },
      "Collider3D": { "extents": { "x": 0.0225, "y": 1.035, "z": 0.485 } }
    },
    {
      "uuid": "e2b7222a-f57d-4dbb-a771-53b24e1ffe3b",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Lower panel, near",
      "Transform3D": { "position": { "x": -0.026, "y": -0.53, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.014, "y": 0.7, "z": 0.68 } }
    },
    {
      "uuid": "b9eb7fdf-77b6-4cbd-aa10-4c4fec6bcb92",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Upper panel, near",
      "Transform3D": { "position": { "x": -0.026, "y": 0.45, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.014, "y": 0.86, "z": 0.68 } }
    },
    {
      "uuid": "f52b8e15-44ed-4563-a901-22c97084ddcc",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Knob, near",
      "Transform3D": { "position": { "x": -0.07, "y": -0.02, "z": 0.41 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.032 }
    },
    {
      "uuid": "5d8fc590-b1be-4260-ae10-19ab74c7fdf2",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Rose, near",
      "Transform3D": { "position": { "x": -0.03, "y": -0.02, "z": 0.41 }, "rotation": { "x": 0, "y": 0, "z": 0.70711, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.036, "height": 0.012 }
    },
    {
      "uuid": "74fbc291-b48e-4150-aa28-60b6a7e02c2d",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Lower panel, far",
      "Transform3D": { "position": { "x": 0.026, "y": -0.53, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.014, "y": 0.7, "z": 0.68 } }
    },
    {
      "uuid": "7b6f27dd-8469-490c-a5e1-4c92dcf792d6",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Upper panel, far",
      "Transform3D": { "position": { "x": 0.026, "y": 0.45, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.014, "y": 0.86, "z": 0.68 } }
    },
    {
      "uuid": "a441b60b-a0c0-4f3a-ac36-02e320655305",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Knob, far",
      "Transform3D": { "position": { "x": 0.07, "y": -0.02, "z": 0.41 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.032 }
    },
    {
      "uuid": "be522a0d-8b21-418d-a42c-32d96405c266",
      "parent": "69ec7c79-42f8-4a01-a3d7-9a9168916f25",
      "name": "Rose, far",
      "Transform3D": { "position": { "x": 0.03, "y": -0.02, "z": 0.41 }, "rotation": { "x": 0, "y": 0, "z": 0.70711, "w": 0.70711 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.036, "height": 0.012 }
    },
    {
      "uuid": "de8de8b2-cc81-48a6-a0d1-f242eead179e",
      "parent": "13609c75-3e56-4fb7-ae36-a94e2a60de37",
      "name": "Moving sound",
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": 0.2 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/DoorMoves.wav}}", "volume_db": -8 },
      "AudioSpatial3D": { "unit_size": 2.5 }
    },
    {
      "uuid": "f45bdef5-3161-4941-a7f5-b3204d306add",
      "parent": "13609c75-3e56-4fb7-ae36-a94e2a60de37",
      "name": "Shut sound",
      "Transform3D": { "position": { "x": 0, "y": 1.05, "z": 0.9 } },
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/DoorShuts.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 2.5 }
    },
    {
      "uuid": "d6d971ee-94f6-44d8-a0ab-725cac523b61",
      "name": "Room lamp",
      "instance": "{{Asset:scenes/lamp.json}}",
      "Transform3D": { "position": { "x": -1, "y": 1.8, "z": -1.35 } }
    },
    {
      "uuid": "552059f6-43b0-4f76-a5c0-3f33a36c94fc",
      "name": "Room switch",
      "instance": "{{Asset:scenes/switch.json}}",
      "Transform3D": { "position": { "x": 3.999, "y": 1.22, "z": 0.86 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "connections": [
        { "on": "Usable.Used", "call": "{{Namespace}}.LightSwitch.Flip" },
        { "on": "LightSwitch.Flipped", "to": "d6d971ee-94f6-44d8-a0ab-725cac523b61", "call": "{{Namespace}}.Lamp.Shine", "with": { "isOn": { "from": "IsOn" } } }
      ]
    },
    {
      "uuid": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Table",
      "Transform3D": { "position": { "x": -1, "y": 0, "z": -1.35 } }
    },
    {
      "uuid": "e749b314-3173-439c-a95c-c2724151b676",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Top",
      "Transform3D": { "position": { "x": 0, "y": 0.74, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakLight.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.7, "y": 0.045, "z": 0.8 } },
      "Collider3D": { "extents": { "x": 0.85, "y": 0.0225, "z": 0.4 } }
    },
    {
      "uuid": "fa568615-bf91-4ef9-aa84-0eed28754a5b",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Apron",
      "Transform3D": { "position": { "x": 0, "y": 0.67, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.5, "y": 0.09, "z": 0.62 } }
    },
    {
      "uuid": "7fa6e755-c2f9-4a2b-aad8-1b75e61c41ea",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Leg 1",
      "Transform3D": { "position": { "x": -0.76, "y": 0.36, "z": -0.32 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.72, "z": 0.07 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.36, "z": 0.035 } }
    },
    {
      "uuid": "16508d9d-a1a2-4b56-aee1-f5d8b2627b08",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Leg 2",
      "Transform3D": { "position": { "x": -0.76, "y": 0.36, "z": 0.32 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.72, "z": 0.07 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.36, "z": 0.035 } }
    },
    {
      "uuid": "347a14bf-c2ad-464c-afc4-488b26735859",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Leg 3",
      "Transform3D": { "position": { "x": 0.76, "y": 0.36, "z": -0.32 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.72, "z": 0.07 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.36, "z": 0.035 } }
    },
    {
      "uuid": "fb211ec5-cb96-43a0-a0d2-fd9ee232192b",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Leg 4",
      "Transform3D": { "position": { "x": 0.76, "y": 0.36, "z": 0.32 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.07, "y": 0.72, "z": 0.07 } },
      "Collider3D": { "extents": { "x": 0.035, "y": 0.36, "z": 0.035 } }
    },
    {
      "uuid": "8b30097b-493f-4272-ade5-0925c895880e",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Blue book",
      "Transform3D": { "position": { "x": -0.35, "y": 0.783, "z": 0.08 }, "rotation": { "x": 0, "y": 0.14944, "z": 0, "w": 0.98877 } },
      "Material3D": { "material": "{{Asset:Assets/Ink.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.3, "y": 0.04, "z": 0.21 } }
    },
    {
      "uuid": "cff41ace-8750-4e62-ad54-5f8503bab42e",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Red book",
      "Transform3D": { "position": { "x": -0.33, "y": 0.82, "z": 0.07 }, "rotation": { "x": 0, "y": -0.05996, "z": 0, "w": 0.9982 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.26, "y": 0.034, "z": 0.19 } }
    },
    {
      "uuid": "d79a3660-6eca-4ace-a04b-506bb4d081e0",
      "parent": "899e16c0-6faf-4480-afea-7abb79b2217e",
      "name": "Cup",
      "Transform3D": { "position": { "x": 0.42, "y": 0.81, "z": 0.14 } },
      "Material3D": { "material": "{{Asset:Assets/Ivory.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.042, "height": 0.095 }
    },
    {
      "uuid": "66e7da2e-410f-4ba3-a114-ffedb4b070b4",
      "name": "Bench",
      "Transform3D": { "position": { "x": -1, "y": 0, "z": -0.42 } }
    },
    {
      "uuid": "26276a0e-6c62-4f87-a7f8-9ccfd8826cc6",
      "parent": "66e7da2e-410f-4ba3-a114-ffedb4b070b4",
      "name": "Seat",
      "Transform3D": { "position": { "x": 0, "y": 0.44, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.4, "y": 0.045, "z": 0.3 } },
      "Collider3D": { "extents": { "x": 0.7, "y": 0.0225, "z": 0.15 } }
    },
    {
      "uuid": "3151997e-36e6-4ea3-aeeb-4673f40b8a3d",
      "parent": "66e7da2e-410f-4ba3-a114-ffedb4b070b4",
      "name": "Left leg",
      "Transform3D": { "position": { "x": -0.55, "y": 0.21, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.42, "z": 0.26 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.21, "z": 0.13 } }
    },
    {
      "uuid": "ef5f8a87-75e9-4351-a31a-58c468f4e5f5",
      "parent": "66e7da2e-410f-4ba3-a114-ffedb4b070b4",
      "name": "Right leg",
      "Transform3D": { "position": { "x": 0.55, "y": 0.21, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 0.42, "z": 0.26 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.21, "z": 0.13 } }
    },
    {
      "uuid": "e50367f8-9b53-4b00-ab4d-aa3ec105f588",
      "name": "Rug",
      "Transform3D": { "position": { "x": 1.55, "y": 0, "z": 0.55 } }
    },
    {
      "uuid": "8d01b839-44c5-419f-adbb-70c24d6092c8",
      "parent": "e50367f8-9b53-4b00-ab4d-aa3ec105f588",
      "name": "Edge",
      "Transform3D": { "position": { "x": 0, "y": 0.004, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.5, "y": 0.008, "z": 1.7 } }
    },
    {
      "uuid": "b28fbc80-3a5b-4221-ac2b-5520f650d1e9",
      "parent": "e50367f8-9b53-4b00-ab4d-aa3ec105f588",
      "name": "Field",
      "Transform3D": { "position": { "x": 0, "y": 0.006, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 2.34, "y": 0.01, "z": 1.54 } }
    },
    {
      "uuid": "7e2a47f3-8cf5-4172-a1bd-27bab381ecf9",
      "parent": "e50367f8-9b53-4b00-ab4d-aa3ec105f588",
      "name": "Stripe",
      "Transform3D": { "position": { "x": 0, "y": 0.007, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.9, "y": 0.011, "z": 1.1 } }
    },
    {
      "uuid": "234db30a-a82a-44ff-a301-bac6889ee694",
      "parent": "e50367f8-9b53-4b00-ab4d-aa3ec105f588",
      "name": "Middle",
      "Transform3D": { "position": { "x": 0, "y": 0.008, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.8, "y": 0.012, "z": 1 } }
    },
    {
      "uuid": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Shelf",
      "Transform3D": { "position": { "x": 2.3, "y": 1.45, "z": -2.84 } }
    },
    {
      "uuid": "3789af90-30a6-4dc1-a3b4-d1212507f209",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Lower board",
      "Transform3D": {},
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.7, "y": 0.035, "z": 0.28 } },
      "Collider3D": { "extents": { "x": 0.85, "y": 0.0175, "z": 0.14 } }
    },
    {
      "uuid": "f406c3f8-410c-441d-ade1-b55997a4e23b",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Upper board",
      "Transform3D": { "position": { "x": 0, "y": 0.42, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 1.7, "y": 0.035, "z": 0.28 } },
      "Collider3D": { "extents": { "x": 0.85, "y": 0.0175, "z": 0.14 } }
    },
    {
      "uuid": "477ebfed-13e8-4a80-aa5c-db9e41f6b887",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 1",
      "Transform3D": { "position": { "x": -0.7225, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Ink.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.032, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "bc2958df-5e4e-4caf-a5c6-cc3a88ad982a",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 2",
      "Transform3D": { "position": { "x": -0.668, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.071, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "9da8a53c-699f-4ba3-a56e-2b22d2bc7d88",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 3",
      "Transform3D": { "position": { "x": -0.6005, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.058, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "0afb68e7-80ad-40b6-ad49-70d9719a7e18",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 4",
      "Transform3D": { "position": { "x": -0.546, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "a18e0887-b7a8-49cb-a103-5502617857c5",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 5",
      "Transform3D": { "position": { "x": -0.5045, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.032, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "4d916ff9-22e6-47e3-a0a9-5ea4e09f910c",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 6",
      "Transform3D": { "position": { "x": -0.45, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Ink.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.071, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "01b23285-ba3d-45c8-ada4-c2eef97f1e26",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 7",
      "Transform3D": { "position": { "x": -0.3825, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.058, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "8480d101-46ac-4d7e-aad4-a3c20215e62e",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 8",
      "Transform3D": { "position": { "x": -0.328, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "c7a9be98-69e8-4690-a99f-dd9371f9b0c2",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 9",
      "Transform3D": { "position": { "x": -0.2865, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.032, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "6d6c95c9-cf05-451e-acaa-7685a8485954",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 10",
      "Transform3D": { "position": { "x": -0.232, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.071, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "e9d5bc7f-c283-489b-abc1-ef1ba71e812f",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 11",
      "Transform3D": { "position": { "x": -0.1645, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Cream.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.058, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "92e78037-c92b-4ae5-a69f-6ed6d4826b30",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 12",
      "Transform3D": { "position": { "x": -0.11, "y": 0.128, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Ink.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.045, "y": 0.22, "z": 0.18 } }
    },
    {
      "uuid": "c76d9fed-587e-47a8-a1ac-05cfdd703933",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 13",
      "Transform3D": { "position": { "x": 0.12, "y": 0.538, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.037, "y": 0.2, "z": 0.18 } }
    },
    {
      "uuid": "fabf4246-5afb-472e-ad09-bb5b7ebf6c11",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 14",
      "Transform3D": { "position": { "x": 0.178, "y": 0.574, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.073, "y": 0.272, "z": 0.18 } }
    },
    {
      "uuid": "b16b0c9d-8fd5-49c9-aa47-4a628d039940",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 15",
      "Transform3D": { "position": { "x": 0.248, "y": 0.55, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.061, "y": 0.224, "z": 0.18 } }
    },
    {
      "uuid": "4bd647b9-94e4-48ba-a07b-f8e95dd69468",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 16",
      "Transform3D": { "position": { "x": 0.306, "y": 0.586, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Walnut.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.049, "y": 0.296, "z": 0.18 } }
    },
    {
      "uuid": "6e4b097c-33d2-40e2-a893-3ef761882632",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 17",
      "Transform3D": { "position": { "x": 0.352, "y": 0.562, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Ink.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.037, "y": 0.248, "z": 0.18 } }
    },
    {
      "uuid": "14919bf9-2734-4c75-ac33-708ef09dc83e",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 18",
      "Transform3D": { "position": { "x": 0.41, "y": 0.538, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.073, "y": 0.2, "z": 0.18 } }
    },
    {
      "uuid": "6c5aca76-14bd-40bf-ac26-0d4d27c7906a",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Book 19",
      "Transform3D": { "position": { "x": 0.48, "y": 0.574, "z": 0.01 } },
      "Material3D": { "material": "{{Asset:Assets/Panel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.061, "y": 0.272, "z": 0.18 } }
    },
    {
      "uuid": "ef31fcd9-e16a-485d-a124-0264b582be12",
      "parent": "844c8b40-ef09-4e7e-a258-dff09e48bdc0",
      "name": "Brass ball",
      "Transform3D": { "position": { "x": -0.4, "y": 0.52, "z": 0.02 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.08 }
    },
    {
      "uuid": "06c58748-0eff-4d0f-ab60-83d9dbbcdd86",
      "name": "Crate",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": 2.75, "y": 0.201, "z": -1.7 }, "rotation": { "x": 0, "y": 0.17411, "z": 0, "w": 0.98473 } }
    },
    {
      "uuid": "c6d973e8-0f7d-4fdc-a3ca-d691e5c62c63",
      "name": "Ball",
      "Transform3D": { "position": { "x": 1.2, "y": 0.131, "z": 1.2 }, "interpolate": true },
      "Material3D": { "material": "{{Asset:Assets/Mustard.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "sphere", "radius": 0.13, "segments": 48, "rings": 24 },
      "RigidBody3D": { "angular_damp": 0.8 },
      "Collider3D": { "shape": "sphere", "radius": 0.13, "bounce": 0.6, "density": 60 },
      "scripts": [
        { "type": "{{Namespace}}.Carriable", "Name": "the ball" },
        { "type": "{{Namespace}}.Knocks", "Sound": "37cf0cb0-3d0a-402b-a4dd-06fa86449911" }
      ],
      "connections": [ { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" } ]
    },
    {
      "uuid": "37cf0cb0-3d0a-402b-a4dd-06fa86449911",
      "parent": "c6d973e8-0f7d-4fdc-a3ca-d691e5c62c63",
      "name": "Knock",
      "Transform3D": {},
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/CrateLands.wav}}", "volume_db": -9, "pitch": 1.6 },
      "AudioSpatial3D": { "unit_size": 3 }
    },
    {
      "uuid": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Store room",
      "Transform3D": { "position": { "x": 6.25, "y": 0, "z": 0 } }
    },
    {
      "uuid": "fbf2ca12-9330-4a67-a5a6-b469eefced97",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Floor",
      "Transform3D": { "position": { "x": 0, "y": -0.1, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/StoneFloor.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.1, "y": 0.2, "z": 4.4 } },
      "Collider3D": { "extents": { "x": 2.05, "y": 0.1, "z": 2.2 } }
    },
    {
      "uuid": "1e94333c-3ca3-478e-a5e6-591861ae45ac",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "North wall",
      "Transform3D": { "position": { "x": 0, "y": 1.4, "z": -2.1 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.1, "y": 2.8, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 2.05, "y": 1.4, "z": 0.1 } }
    },
    {
      "uuid": "a247d001-c7e9-490b-ac86-dd015ed2495e",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "South wall",
      "Transform3D": { "position": { "x": 0, "y": 1.4, "z": 2.1 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 4.1, "y": 2.8, "z": 0.2 } },
      "Collider3D": { "extents": { "x": 2.05, "y": 1.4, "z": 0.1 } }
    },
    {
      "uuid": "dbffcac8-99a1-48ec-a38e-19312e00a853",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "East wall",
      "Transform3D": { "position": { "x": 2.15, "y": 1.4, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.2, "y": 2.8, "z": 4.4 } },
      "Collider3D": { "extents": { "x": 0.1, "y": 1.4, "z": 2.2 } }
    },
    {
      "uuid": "84e09eeb-05f4-4284-a498-9b1384e2fef9",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "West lining, left",
      "Transform3D": { "position": { "x": -2.04, "y": 1.4, "z": -1.28 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.02, "y": 2.8, "z": 1.44 } }
    },
    {
      "uuid": "44d68e2a-33e1-4f31-ae3a-1624933ee394",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "West lining, right",
      "Transform3D": { "position": { "x": -2.04, "y": 1.4, "z": 1.28 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.02, "y": 2.8, "z": 1.44 } }
    },
    {
      "uuid": "2a68fe56-a1bc-4805-ab2c-5338015fec1d",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "West lining, above",
      "Transform3D": { "position": { "x": -2.04, "y": 2.48, "z": 0 } },
      "Material3D": { "material": "{{Asset:Assets/Stone.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.02, "y": 0.64, "z": 1.12 } }
    },
    {
      "uuid": "0f87379b-4a8b-4222-a6c8-f9049c669fda",
      "name": "Store room lamp",
      "instance": "{{Asset:scenes/lamp.json}}",
      "Transform3D": { "position": { "x": 6.4, "y": 2, "z": 0 } }
    },
    {
      "uuid": "2ba5786f-f6b0-43e2-a821-4ea88c2cf698",
      "name": "Store room switch",
      "instance": "{{Asset:scenes/switch.json}}",
      "Transform3D": { "position": { "x": 4.222, "y": 1.22, "z": 0.86 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 } },
      "connections": [
        { "on": "Usable.Used", "call": "{{Namespace}}.LightSwitch.Flip" },
        { "on": "LightSwitch.Flipped", "to": "0f87379b-4a8b-4222-a6c8-f9049c669fda", "call": "{{Namespace}}.Lamp.Shine", "with": { "isOn": { "from": "IsOn" } } }
      ]
    },
    {
      "uuid": "543eacfc-d11e-4d4a-abd1-e90e94f2ee7d",
      "name": "Crate 2",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": 7.6, "y": 0.201, "z": -1.5 }, "rotation": { "x": 0, "y": 0.04998, "z": 0, "w": 0.99875 } }
    },
    {
      "uuid": "f9197306-2b84-4999-a404-b2e9d1d19328",
      "name": "Crate 3",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": 7.12, "y": 0.201, "z": -1.62 }, "rotation": { "x": 0, "y": -0.05996, "z": 0, "w": 0.9982 } }
    },
    {
      "uuid": "f05a1e5b-4b0b-4e7b-a618-3c9de25303bd",
      "name": "Crate 4",
      "instance": "{{Asset:scenes/crate.json}}",
      "Transform3D": { "position": { "x": 7.38, "y": 0.603, "z": -1.56 }, "rotation": { "x": 0, "y": 0.09983, "z": 0, "w": 0.995 } }
    },
    {
      "uuid": "302323ec-606d-4d17-aad0-53b334ad5151",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack, lower",
      "Transform3D": { "position": { "x": 1.83, "y": 0.6, "z": 0.7 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.42, "y": 0.04, "z": 1.9 } },
      "Collider3D": { "extents": { "x": 0.21, "y": 0.02, "z": 0.95 } }
    },
    {
      "uuid": "6760513f-7b09-4917-aa98-1eea132172d2",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack, upper",
      "Transform3D": { "position": { "x": 1.83, "y": 1.3, "z": 0.7 } },
      "Material3D": { "material": "{{Asset:Assets/Oak.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.42, "y": 0.04, "z": 1.9 } },
      "Collider3D": { "extents": { "x": 0.21, "y": 0.02, "z": 0.95 } }
    },
    {
      "uuid": "5659158b-c7cc-486b-ae54-ecd8828e12e9",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack post 1",
      "Transform3D": { "position": { "x": 1.66, "y": 0.75, "z": -0.21 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.5, "z": 0.05 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.75, "z": 0.025 } }
    },
    {
      "uuid": "5ea8ad87-ac05-4118-a470-44f536145f9b",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack post 2",
      "Transform3D": { "position": { "x": 2, "y": 0.75, "z": -0.21 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.5, "z": 0.05 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.75, "z": 0.025 } }
    },
    {
      "uuid": "92daa89f-1073-413b-a707-f6b2ff404e02",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack post 3",
      "Transform3D": { "position": { "x": 1.66, "y": 0.75, "z": 1.61 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.5, "z": 0.05 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.75, "z": 0.025 } }
    },
    {
      "uuid": "4689b586-4c00-4132-a8dc-81904b80fe68",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Rack post 4",
      "Transform3D": { "position": { "x": 2, "y": 0.75, "z": 1.61 } },
      "Material3D": { "material": "{{Asset:Assets/OakDark.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "size": { "x": 0.05, "y": 1.5, "z": 0.05 } },
      "Collider3D": { "extents": { "x": 0.025, "y": 0.75, "z": 0.025 } }
    },
    {
      "uuid": "3928c92f-208d-4a31-a251-278e75b1166a",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Jar 1",
      "Transform3D": { "position": { "x": 1.83, "y": 1.42, "z": 0.05 } },
      "Material3D": { "material": "{{Asset:Assets/Brass.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.075, "height": 0.2 }
    },
    {
      "uuid": "6c4eccac-82cd-4439-a158-992164befe72",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Jar 2",
      "Transform3D": { "position": { "x": 1.83, "y": 1.42, "z": 0.43 } },
      "Material3D": { "material": "{{Asset:Assets/Ivory.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.075, "height": 0.2 }
    },
    {
      "uuid": "eecd0bac-103c-432d-a160-3d111cb5e72c",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Jar 3",
      "Transform3D": { "position": { "x": 1.83, "y": 1.42, "z": 0.81 } },
      "Material3D": { "material": "{{Asset:Assets/Enamel.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.075, "height": 0.2 }
    },
    {
      "uuid": "2d0361b4-c5f1-44b8-a493-a055899c210e",
      "parent": "63cb044e-8c86-47c8-af9e-6f45ec4e0879",
      "name": "Jar 4",
      "Transform3D": { "position": { "x": 1.83, "y": 1.42, "z": 1.19 } },
      "Material3D": { "material": "{{Asset:Assets/Terracotta.mat3d}}" },
      "MeshInstance3D": {},
      "PrimitiveMesh3D": { "shape": "cylinder", "radius": 0.075, "height": 0.2 }
    }
  ]
}
