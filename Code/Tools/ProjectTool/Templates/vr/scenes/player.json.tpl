{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "adeeb7b6-ee56-47cd-ae60-4f4161103be2",
      "name": "Player",
      "Transform3D": { "interpolate": true },
      "groups": ["player"],
      "XrOrigin3D": { "floor": "standing" },
      "XrLocomotion3D": { "moving": "teleport", "turning": "snap", "collision_mask": 1 },
      "CharacterBody3D": {},
      "Collider3D": { "shape": "capsule", "radius": 0.25, "height": 1.75, "offset": { "x": 0, "y": 0.875, "z": 0 }, "collision_layer": 4, "collision_mask": 1 },
      "scripts": [ { "type": "{{Namespace}}.Walker", "Head": "9b143bc4-14e0-49a3-841b-1d84325b81de" } ]
    },
    {
      "uuid": "9b143bc4-14e0-49a3-841b-1d84325b81de",
      "parent": "adeeb7b6-ee56-47cd-ae60-4f4161103be2",
      "name": "Head",
      "Transform3D": { "position": { "x": 0, "y": 1.65, "z": 0 } },
      "XrCamera3D": {},
      "Camera3D": { "field_of_view": 1.13446, "far": 200, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 10.4, "local": false },
      "RayCast3D": { "target": { "x": 0, "y": 0, "z": -2.5 } },
      "scripts": [ { "type": "{{Namespace}}.MouseHand" } ]
    },
    {
      "uuid": "6ddb85d9-dbd3-473d-88ee-7b3a7e92df0b",
      "parent": "adeeb7b6-ee56-47cd-ae60-4f4161103be2",
      "name": "Left hand",
      "Transform3D": { "position": { "x": -0.25, "y": 1.1, "z": -0.35 } },
      "XrController3D": { "hand": "left", "pose": "grip" },
      "XrControllerModel3D": {},
      "XrGrabber3D": {}
    },
    {
      "uuid": "01f469d1-5106-4562-9550-3d37ecae7473",
      "parent": "adeeb7b6-ee56-47cd-ae60-4f4161103be2",
      "name": "Right hand",
      "Transform3D": { "position": { "x": 0.25, "y": 1.1, "z": -0.35 } },
      "XrController3D": { "hand": "right", "pose": "grip" },
      "XrControllerModel3D": {},
      "XrGrabber3D": {}
    }
  ]
}
