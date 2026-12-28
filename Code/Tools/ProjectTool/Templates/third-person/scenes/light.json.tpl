{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Light",
      "Transform3D": {},
      "Area3D": {},
      "Collider3D": { "shape": "sphere", "radius": 0.75, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "scripts": [ { "type": "{{Namespace}}.LostLight", "Crystal": "08f9e336-a868-47f6-bd17-364ab2bbce75", "FoundSound": "20785c6d-2894-4a9d-abc4-3f28d141a591" } ],
      "connections": [
        { "on": "Area3D.BodyEntered", "call": "{{Namespace}}.LostLight.Touch", "with": { "body": { "from": "Body" } } },
        { "on": "LostLight.Seated", "to": "83286359-91a1-4f3c-9753-8634cfc3b578", "call": "AudioPlayer.Play" }
      ]
    },
    {
      "uuid": "08f9e336-a868-47f6-bd17-364ab2bbce75",
      "parent": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Crystal",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Crystal.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Glow", "material": "{{Asset:Assets/Materials/Crystal.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Floats" } ]
    },
    {
      "uuid": "2d6f199c-b654-48d1-80b9-83fecfb9ee4f",
      "parent": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Shine",
      "Transform3D": {},
      "PointLight3D": { "color": { "r": 1, "g": 0.62, "b": 0.24, "a": 1 }, "intensity": 9000, "range": 6, "radius": 0.15 }
    },
    {
      "uuid": "1cb4f656-7bd6-431e-8104-17efac5caaf8",
      "parent": "08f9e336-a868-47f6-bd17-364ab2bbce75",
      "name": "Halo",
      "Transform3D": {},
      "Sprite3D": { "picture": "{{Asset:Assets/Halo.png}}", "pixel_size": 0.0125, "billboard": "enabled", "blend": "additive", "tint": { "r": 1, "g": 0.66, "b": 0.26, "a": 0.55 } }
    },
    {
      "uuid": "96718262-8297-45ca-80c3-992f2412e135",
      "parent": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Sparks",
      "Transform3D": {},
      "Particles3D": { "amount": 12, "lifetime": 1.4, "randomness": 0.5, "emission_shape": "sphere", "emission_radius": 0.32, "spread": 1.2, "speed_min": 0.1, "speed_max": 0.45, "gravity": { "x": 0, "y": 0.5, "z": 0 }, "size": 0.1, "scale_min": 0.5, "scale_end": 0, "color": { "r": 1, "g": 0.76, "b": 0.36, "a": 1 }, "blend": "additive", "unshaded": true }
    },
    {
      "uuid": "20785c6d-2894-4a9d-abc4-3f28d141a591",
      "parent": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Found",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Found.wav}}", "volume_db": -5 }
    },
    {
      "uuid": "83286359-91a1-4f3c-9753-8634cfc3b578",
      "parent": "7c1e9e08-7222-4937-b696-9c2274dcd9a8",
      "name": "Brought",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Brought.wav}}", "volume_db": -8 }
    }
  ]
}
