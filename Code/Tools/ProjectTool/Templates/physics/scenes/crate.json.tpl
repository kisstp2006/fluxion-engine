{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "67a50d81-068b-444e-b572-d34437ce0d30",
      "name": "Crate",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Crate.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "RigidBody3D": { "linear_damp": 0.5 },
      "Collider3D": { "extents": { "x": 0.3, "y": 0.3, "z": 0.3 }, "friction": 0.5, "density": 90, "collision_layer": 3 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Heavy.wav}}", "volume_db": -7 },
      "AudioSpatial3D": { "unit_size": 6 },
      "connections": [
        { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" },
        { "on": "Knocks.Knocked", "to": "0c4fa5e0-8ca9-4f4b-afc4-2ff0a197c05d", "call": "{{Namespace}}.Puffs.Give", "with": { "force": { "from": "Force" }, "push": { "from": "Push" } } }
      ]
    },
    {
      "uuid": "0c4fa5e0-8ca9-4f4b-afc4-2ff0a197c05d",
      "parent": "67a50d81-068b-444e-b572-d34437ce0d30",
      "name": "Dust",
      "Transform3D": {},
      "Particles3D": { "emitting": false, "amount": 1, "lifetime": 0.7, "randomness": 0.5, "emission_shape": "sphere", "emission_radius": 0.08, "direction": { "x": 0, "y": 1, "z": 0 }, "spread": 1.5, "speed_min": 0.3, "speed_max": 1.1, "damping_min": 1.5, "damping_max": 2.5, "gravity": { "x": 0, "y": -0.4, "z": 0 }, "size": 0.13, "scale_min": 0.5, "scale_end": 2, "color": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0.5 }, "color_end": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Puffs", "Radius": 0.3 } ]
    }
  ]
}
