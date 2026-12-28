{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Hero",
      "Transform3D": { "interpolate": true },
      "CharacterBody3D": { "max_step_height": 0.36 },
      "Collider3D": { "shape": "capsule", "radius": 0.28, "height": 1.2, "offset": { "x": 0, "y": 0.6, "z": 0 }, "collision_layer": 2, "collision_mask": 5 },
      "scripts": [
        { "type": "{{Namespace}}.Hero" },
        { "type": "{{Namespace}}.LightBearer" },
        { "type": "{{Namespace}}.SafeGround" },
        { "type": "{{Namespace}}.Cheer", "Looks": "6b6de313-ac32-4335-ada4-043e370084c9" }
      ]
    },
    {
      "uuid": "6b6de313-ac32-4335-ada4-043e370084c9",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Figure",
      "Transform3D": {}
    },
    {
      "uuid": "57088d06-a781-4c6f-aaf8-708cb7d52bc0",
      "parent": "6b6de313-ac32-4335-ada4-043e370084c9",
      "name": "Looks",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Gait", "Walker": "dc693088-3b05-4660-95be-0de4f8114637", "Body": "6cf3cd89-cc05-4ffe-8b87-54a609244c24", "Head": "cc390876-ce58-41b7-8db5-841fafb23107", "LeftLeg": "f3047cb7-5ccb-4b07-a009-e3802f2307a9", "RightLeg": "3252ebc5-9f2f-4588-9afc-a2d06dcf84b6", "LeftArm": "2acd2a00-fbba-4849-b033-1cde3999c33a", "RightArm": "abb41790-a995-4cd3-a32a-06bcebecbb08" }
      ],
      "connections": [
        { "on": "Gait.Stepped", "to": "c10a8550-f210-42ab-a837-372cc2f3712b", "call": "{{Namespace}}.Steps.Play" },
        { "on": "Gait.Jumped", "to": "a43e27f1-e4db-4a2a-b474-6c8e6c328b40", "call": "AudioPlayer.Play" },
        { "on": "Gait.Landed", "to": "4fefe6a0-3f4b-430b-bd39-f20c82f2f961", "call": "{{Namespace}}.Landing.Land", "with": { "speed": { "from": "Speed" } } }
      ]
    },
    {
      "uuid": "6cf3cd89-cc05-4ffe-8b87-54a609244c24",
      "parent": "57088d06-a781-4c6f-aaf8-708cb7d52bc0",
      "name": "Body",
      "Transform3D": { "position": { "x": 0, "y": 0.4, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroBody.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" }, { "surface": "Shell", "material": "{{Asset:Assets/Materials/Shell.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Glow", "material": "{{Asset:Assets/Materials/Glow.mat3d}}" } ] }
    },
    {
      "uuid": "cc390876-ce58-41b7-8db5-841fafb23107",
      "parent": "6cf3cd89-cc05-4ffe-8b87-54a609244c24",
      "name": "Head",
      "Transform3D": { "position": { "x": 0, "y": 0.4, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroHead.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Shell", "material": "{{Asset:Assets/Materials/Shell.mat3d}}" }, { "surface": "Face", "material": "{{Asset:Assets/Materials/Face.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" }, { "surface": "Glow", "material": "{{Asset:Assets/Materials/Glow.mat3d}}" } ] }
    },
    {
      "uuid": "d6850e52-fe87-407d-8a53-23a59c3e62a0",
      "parent": "cc390876-ce58-41b7-8db5-841fafb23107",
      "name": "Eyes",
      "Transform3D": { "position": { "x": 0, "y": 0.2, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroEyes.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Eyes", "material": "{{Asset:Assets/Materials/Eyes.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Blinks" } ]
    },
    {
      "uuid": "c35f8935-dfd7-4c1f-9b16-635f32cfbf57",
      "parent": "6cf3cd89-cc05-4ffe-8b87-54a609244c24",
      "name": "Scarf",
      "Transform3D": { "position": { "x": 0, "y": 0.4, "z": 0.14 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroScarf.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Scarf", "Walker": "dc693088-3b05-4660-95be-0de4f8114637" } ]
    },
    {
      "uuid": "2acd2a00-fbba-4849-b033-1cde3999c33a",
      "parent": "6cf3cd89-cc05-4ffe-8b87-54a609244c24",
      "name": "Left arm",
      "Transform3D": { "position": { "x": -0.205, "y": 0.29, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": -0.08716, "w": 0.99619 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroArm.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Shell", "material": "{{Asset:Assets/Materials/Shell.mat3d}}" }, { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" } ] }
    },
    {
      "uuid": "abb41790-a995-4cd3-a32a-06bcebecbb08",
      "parent": "6cf3cd89-cc05-4ffe-8b87-54a609244c24",
      "name": "Right arm",
      "Transform3D": { "position": { "x": 0.205, "y": 0.29, "z": 0 }, "rotation": { "x": 0, "y": 0, "z": 0.08716, "w": 0.99619 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroArm.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Shell", "material": "{{Asset:Assets/Materials/Shell.mat3d}}" }, { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" } ] }
    },
    {
      "uuid": "f3047cb7-5ccb-4b07-a009-e3802f2307a9",
      "parent": "57088d06-a781-4c6f-aaf8-708cb7d52bc0",
      "name": "Left leg",
      "Transform3D": { "position": { "x": -0.095, "y": 0.4, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroLeg.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "3252ebc5-9f2f-4588-9afc-a2d06dcf84b6",
      "parent": "57088d06-a781-4c6f-aaf8-708cb7d52bc0",
      "name": "Right leg",
      "Transform3D": { "position": { "x": 0.095, "y": 0.4, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/HeroLeg.glb}}#mesh/0", "layers": 2, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Joints", "material": "{{Asset:Assets/Materials/Joints.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "cecbd747-3dfd-4c19-91be-9e21e50672ef",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Shade below",
      "Transform3D": { "position": { "x": 0, "y": -3.9, "z": 0 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "size": { "x": 0.85, "y": 0.85, "z": 8 }, "color": { "r": 0, "g": 0, "b": 0, "a": 0.42 }, "depth_fade": 0.05 }
    },
    {
      "uuid": "5a6bec24-80d8-4e0c-a04d-0e537f671706",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Dust",
      "Transform3D": { "position": { "x": 0, "y": 0.06, "z": 0 } },
      "Particles3D": { "emitting": false, "one_shot": true, "explosiveness": 1, "amount": 14, "lifetime": 0.55, "emission_shape": "ring", "emission_radius": 0.2, "spread": 0.3, "speed_min": 0.2, "speed_max": 0.6, "gravity": { "x": 0, "y": 0, "z": 0 }, "radial_accel_min": 2, "radial_accel_max": 5, "damping_min": 2, "damping_max": 3, "size": 0.26, "scale_min": 0.6, "scale_end": 2, "color": { "r": 0.75, "g": 0.66, "b": 0.5, "a": 0.5 } }
    },
    {
      "uuid": "c10a8550-f210-42ab-a837-372cc2f3712b",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Steps",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Steps" } ]
    },
    {
      "uuid": "672cee55-0a4f-4fc7-b301-465844610623",
      "parent": "c10a8550-f210-42ab-a837-372cc2f3712b",
      "name": "Step 1",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step1.wav}}", "volume_db": -13 }
    },
    {
      "uuid": "de2a77f5-cfe2-405b-8daf-c2598418f2e2",
      "parent": "c10a8550-f210-42ab-a837-372cc2f3712b",
      "name": "Step 2",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step2.wav}}", "volume_db": -13 }
    },
    {
      "uuid": "c99738ce-0f6d-4467-b458-d75aa10045ff",
      "parent": "c10a8550-f210-42ab-a837-372cc2f3712b",
      "name": "Step 3",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step3.wav}}", "volume_db": -13 }
    },
    {
      "uuid": "5ed2cd32-c896-40d0-bb57-d6f22c296d6c",
      "parent": "c10a8550-f210-42ab-a837-372cc2f3712b",
      "name": "Step 4",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Step4.wav}}", "volume_db": -13 }
    },
    {
      "uuid": "a43e27f1-e4db-4a2a-b474-6c8e6c328b40",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Jump",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Jump.wav}}", "volume_db": -9 }
    },
    {
      "uuid": "4fefe6a0-3f4b-430b-bd39-f20c82f2f961",
      "parent": "dc693088-3b05-4660-95be-0de4f8114637",
      "name": "Land",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Land.wav}}", "volume_db": -7 },
      "scripts": [ { "type": "{{Namespace}}.Landing", "Dust": "5a6bec24-80d8-4e0c-a04d-0e537f671706" } ]
    }
  ]
}
