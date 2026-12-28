{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "843e00f0-6996-49d5-be01-88ba1a4b7da9",
      "name": "Lantern",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Lantern.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Stone.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Bark.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glass.mat3d}}" }, { "surface": "Roof", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.12, "height": 2.2, "offset": { "x": 0, "y": 1.1, "z": 0 }, "collision_layer": 4 }
    },
    {
      "uuid": "87a7c49e-e296-4ff7-893f-f785b29a158c",
      "parent": "843e00f0-6996-49d5-be01-88ba1a4b7da9",
      "name": "Flame",
      "enabled": false,
      "instance": "{{Asset:scenes/flame.json}}",
      "Transform3D": { "position": { "x": 0, "y": 1.96, "z": 0 } }
    },
    {
      "uuid": "9d3b28a2-b869-4797-9ad6-c0d6095875aa",
      "parent": "87a7c49e-e296-4ff7-893f-f785b29a158c",
      "name": "Flies",
      "Transform3D": {},
      "Particles3D": { "amount": 7, "lifetime": 5, "randomness": 0.4, "emission_shape": "sphere_surface", "emission_radius": 0.55, "spread": 3.14, "speed_min": 0.1, "speed_max": 0.35, "gravity": { "x": 0, "y": 0, "z": 0 }, "radial_accel_min": -0.25, "radial_accel_max": -0.05, "tangential_accel_min": -0.3, "tangential_accel_max": 0.3, "size": 0.045, "scale_min": 0.6, "scale_end": 0.4, "color": { "r": 1, "g": 0.8, "b": 0.36, "a": 1 }, "blend": "additive", "unshaded": true }
    }
  ]
}
