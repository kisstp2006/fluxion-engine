{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Cart",
      "Transform3D": {},
      "scripts": [
        { "type": "{{Namespace}}.Stand", "Title": "Cart", "About": "Four wheels on hinges, each with a motor of its own. Drive over the bumps, and through the skittles.", "Source": "Game/Cart.cs only says how fast the motors turn. In scenes/wheel.json, set the Friction to 0.1, and it drives on ice.", "Distance": 7, "Middle": 0.06 },
        { "type": "{{Namespace}}.Experiment", "Does": "", "Steers": "Drive" }
      ]
    },
    {
      "uuid": "72292bc4-f399-4ebe-9e75-94bfaea05587",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Chalk line",
      "Transform3D": { "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Frame.png}}", "size": { "x": 6.2, "y": 5.2, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "77e797ae-5de4-403f-92cb-788d87d64dcb",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Name",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.1 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Cart.png}}", "size": { "x": 1.58974, "y": 1.58974, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.95 } }
    },
    {
      "uuid": "2abd5f41-720f-45af-a0f2-88cfbb184865",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Kerbs",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.32 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Kerbs.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" } ] }
    },
    {
      "uuid": "5d59c552-e388-414f-87f7-113f731edc5c",
      "parent": "2abd5f41-720f-45af-a0f2-88cfbb184865",
      "name": "Behind",
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": -2.1 } },
      "Collider3D": { "extents": { "x": 2.85, "y": 0.11, "z": 0.045 } }
    },
    {
      "uuid": "098e6b3c-7afb-4301-abac-a68fc45741ee",
      "parent": "2abd5f41-720f-45af-a0f2-88cfbb184865",
      "name": "On the left",
      "Transform3D": { "position": { "x": -2.85, "y": 0.11, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.11, "z": 2.1 } }
    },
    {
      "uuid": "545e659e-d88b-4b6e-b9be-9a6b52515762",
      "parent": "2abd5f41-720f-45af-a0f2-88cfbb184865",
      "name": "In front",
      "Transform3D": { "position": { "x": 0, "y": 0.11, "z": 2.1 } },
      "Collider3D": { "extents": { "x": 2.85, "y": 0.11, "z": 0.045 } }
    },
    {
      "uuid": "741837e2-fe90-44b2-b14b-f17d76ff3295",
      "parent": "2abd5f41-720f-45af-a0f2-88cfbb184865",
      "name": "On the right",
      "Transform3D": { "position": { "x": 2.85, "y": 0.11, "z": 0 } },
      "Collider3D": { "extents": { "x": 0.045, "y": 0.11, "z": 2.1 } }
    },
    {
      "uuid": "395a622f-b2f8-4ff5-8c79-3d4ce6f392d3",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Course",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": -0.32 }, "rotation": { "x": -0.70711, "y": 0, "z": 0, "w": 0.70711 } },
      "Decal": { "texture": "{{Asset:Assets/Chalk/Round track.png}}", "size": { "x": 5.2, "y": 3.7, "z": 0.06 }, "color": { "r": 0.92, "g": 0.93, "b": 0.9, "a": 0.8 } }
    },
    {
      "uuid": "ef723cc7-8a0d-4126-ad2f-5e00bb02bb48",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Bump 1",
      "Transform3D": { "position": { "x": -0.75, "y": -0.08, "z": -1.45 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bump.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.14, "height": 1.1, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 }, "friction": 1 }
    },
    {
      "uuid": "b252cbfe-574a-4c86-b9c7-90208fb411c7",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Bump 2",
      "Transform3D": { "position": { "x": -0.25, "y": -0.08, "z": -1.45 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bump.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.14, "height": 1.1, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 }, "friction": 1 }
    },
    {
      "uuid": "4773bc4e-88e0-4699-9fef-ba1d357056fe",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Bump 3",
      "Transform3D": { "position": { "x": 0.25, "y": -0.08, "z": -1.45 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bump.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Paint", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" } ] },
      "Collider3D": { "shape": "cylinder", "radius": 0.14, "height": 1.1, "rotation": { "x": 0.70711, "y": 0, "z": 0, "w": 0.70711 }, "friction": 1 }
    },
    {
      "uuid": "455a723e-3e25-4892-9ec4-d6d8d62bd7db",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 1",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": 0.32, "y": 0.281, "z": -0.32 }, "interpolate": true }
    },
    {
      "uuid": "0f4e4fd3-5cb7-4fc2-93d9-41ac0043dacb",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 2",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0.281, "z": -0.14 }, "interpolate": true }
    },
    {
      "uuid": "73dbfbcc-0600-4603-aeb7-e1efcc9241f4",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 3",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0.281, "z": -0.5 }, "interpolate": true }
    },
    {
      "uuid": "c20a1235-08bd-44d4-a606-9dbcdb0f9e59",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 4",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": -0.32, "y": 0.281, "z": 0.04 }, "interpolate": true }
    },
    {
      "uuid": "d1e6d45a-9b15-4dec-91f6-b4fa04c132e4",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 5",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": -0.32, "y": 0.281, "z": -0.32 }, "interpolate": true }
    },
    {
      "uuid": "e2cc5e41-8210-41aa-a3ec-547e46dcb5b2",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Skittle 6",
      "instance": "{{Asset:scenes/skittle.json}}",
      "Transform3D": { "position": { "x": -0.32, "y": 0.281, "z": -0.68 }, "interpolate": true }
    },
    {
      "uuid": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Cart",
      "Transform3D": { "position": { "x": -0.9, "y": 0.231, "z": 0.81 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Cart.glb}}#mesh/0", "gi_mode": "dynamic" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Coral", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Cream", "material": "{{Asset:Assets/Materials/Cream.mat3d}}" }, { "surface": "Dark", "material": "{{Asset:Assets/Materials/Dark wood.mat3d}}" }, { "surface": "Yellow", "material": "{{Asset:Assets/Materials/Yellow.mat3d}}" }, { "surface": "Blue", "material": "{{Asset:Assets/Materials/Blue.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Birch.mat3d}}" }, { "surface": "Ink", "material": "{{Asset:Assets/Materials/Ink.mat3d}}" } ] },
      "RigidBody3D": { "angular_damp": 0.6 },
      "Collider3D": { "extents": { "x": 0.25, "y": 0.085, "z": 0.58 }, "density": 160, "friction": 0.3 },
      "scripts": [ { "type": "{{Namespace}}.Cart", "FrontLeft": "af48942c-b517-48ee-889f-331d583ad2ca", "FrontRight": "dc3ca8e5-24e0-4450-92e0-f8a23928c778", "BackLeft": "38dbabdb-7dbf-476d-9c01-465d544222e6", "BackRight": "11bd04a1-20cc-4ae7-83f5-d10a1528bc7a", "Hum": "a05edd4d-76fa-4cef-9a5a-ac3f3bc12ab8" } ]
    },
    {
      "uuid": "1e53c422-1b20-4b49-9ca0-17513ee15eb5",
      "parent": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9",
      "name": "Driver",
      "Transform3D": { "position": { "x": 0, "y": 0.3, "z": 0.05 } },
      "Collider3D": { "extents": { "x": 0.13, "y": 0.27, "z": 0.13 }, "density": 40 }
    },
    {
      "uuid": "a05edd4d-76fa-4cef-9a5a-ac3f3bc12ab8",
      "parent": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9",
      "name": "Hum",
      "Transform3D": {},
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Motor.wav}}", "volume_db": -16, "loop": true, "autoplay": true },
      "AudioSpatial3D": { "unit_size": 6 }
    },
    {
      "uuid": "af48942c-b517-48ee-889f-331d583ad2ca",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Front left",
      "instance": "{{Asset:scenes/wheel.json}}",
      "Transform3D": { "position": { "x": -0.53, "y": 0.211, "z": 0.48 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "Joint3D": { "kind": "hinge", "connected": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9", "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": -0.33, "y": -0.02, "z": -0.37 }, "connected_rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "scripts": [ { "type": "{{Namespace}}.Motor", "Speed": 0, "Strength": 9, "Eagerness": 5 } ]
    },
    {
      "uuid": "dc3ca8e5-24e0-4450-92e0-f8a23928c778",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Front right",
      "instance": "{{Asset:scenes/wheel.json}}",
      "Transform3D": { "position": { "x": -0.53, "y": 0.211, "z": 1.14 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "Joint3D": { "kind": "hinge", "connected": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9", "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": 0.33, "y": -0.02, "z": -0.37 }, "connected_rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "scripts": [ { "type": "{{Namespace}}.Motor", "Speed": 0, "Strength": 9, "Eagerness": 5 } ]
    },
    {
      "uuid": "38dbabdb-7dbf-476d-9c01-465d544222e6",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Back left",
      "instance": "{{Asset:scenes/wheel.json}}",
      "Transform3D": { "position": { "x": -1.27, "y": 0.211, "z": 0.48 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "Joint3D": { "kind": "hinge", "connected": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9", "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": -0.33, "y": -0.02, "z": 0.37 }, "connected_rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "scripts": [ { "type": "{{Namespace}}.Motor", "Speed": 0, "Strength": 9, "Eagerness": 5 } ]
    },
    {
      "uuid": "11bd04a1-20cc-4ae7-83f5-d10a1528bc7a",
      "parent": "55243cf7-ccb7-4575-b11f-64113b94a3ba",
      "name": "Back right",
      "instance": "{{Asset:scenes/wheel.json}}",
      "Transform3D": { "position": { "x": -1.27, "y": 0.211, "z": 1.14 }, "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "interpolate": true },
      "Joint3D": { "kind": "hinge", "connected": "fe9b68f4-20e2-4129-b8f8-f23f9e3f34f9", "rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 }, "connected_position": { "x": 0.33, "y": -0.02, "z": 0.37 }, "connected_rotation": { "x": 0, "y": -0.70711, "z": 0, "w": 0.70711 } },
      "scripts": [ { "type": "{{Namespace}}.Motor", "Speed": 0, "Strength": 9, "Eagerness": 5 } ]
    }
  ]
}
