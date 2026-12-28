{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "a790681a-124f-493a-ab69-39a1539613be",
      "name": "Ball",
      "Transform3D": { "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ball.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Stripe", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6 },
      "Collider3D": { "shape": "sphere", "radius": 0.16, "friction": 0.7, "bounce": 0.35, "density": 300 },
      "scripts": [ { "type": "{{Namespace}}.Knocks" } ],
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Bounce.wav}}", "volume_db": -5 },
      "AudioSpatial3D": { "unit_size": 6 },
      "connections": [
        { "on": "Collider3D.ContactBegan", "call": "{{Namespace}}.Knocks.Knock" },
        { "on": "Knocks.Knocked", "to": "6c39aff1-c3a0-41a9-872b-ed7443036462", "call": "{{Namespace}}.Puffs.Give", "with": { "force": { "from": "Force" }, "push": { "from": "Push" } } }
      ]
    },
    {
      "uuid": "6c39aff1-c3a0-41a9-872b-ed7443036462",
      "parent": "a790681a-124f-493a-ab69-39a1539613be",
      "name": "Dust",
      "Transform3D": {},
      "Particles3D": { "emitting": false, "amount": 1, "lifetime": 0.7, "randomness": 0.5, "emission_shape": "sphere", "emission_radius": 0.08, "direction": { "x": 0, "y": 1, "z": 0 }, "spread": 1.5, "speed_min": 0.3, "speed_max": 1.1, "damping_min": 1.5, "damping_max": 2.5, "gravity": { "x": 0, "y": -0.4, "z": 0 }, "size": 0.13, "scale_min": 0.5, "scale_end": 2, "color": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0.5 }, "color_end": { "r": 0.9, "g": 0.88, "b": 0.82, "a": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Puffs", "Radius": 0.16 } ]
    }
  ]
}
