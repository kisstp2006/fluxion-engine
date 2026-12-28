{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "6473951b-b514-4ad4-b845-f8c933c3531c",
      "name": "World",
      "Sky3D": { "altitude": 300, "haze_density": 0.6, "cloud_bottom": 2700, "cloud_top": 3800, "cloud_scale": 2600, "cloud_coverage": 0.34, "cloud_density": 0.4, "cloud_distance": 45000, "cloud_wind_speed": 14, "cloud_shadows": 0 },
      "Environment": { "ambient_intensity": 9000, "tonemap": "neutral", "glow": true, "glow_intensity": 0.05, "glow_spread": 0.65 },
      "GlobalIllumination3D": { "screen_radius": 0.9, "bounce_lights": 18 }
    },
    {
      "uuid": "88699505-62f9-4135-a962-51081e490d34",
      "name": "Sun",
      "Transform3D": { "rotation": { "x": -0.39455, "y": -0.32479, "z": -0.15145, "w": 0.84611 } },
      "DirectionalLight3D": { "color": { "r": 1, "g": 0.97, "b": 0.92, "a": 1 }, "illuminance": 128000, "body": "sun" },
      "Shadow3D": { "max_distance": 90, "blur": 1.6, "contact_length": 0 },
      "scripts": [
        { "type": "{{Namespace}}.Evening", "EveningSun": "2a398847-9847-4e33-8456-5830a760fd16", "Eye": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "Beams": "3d961a84-8020-4811-a7fc-f5f13a5e4b3b" }
      ]
    },
    {
      "uuid": "2a398847-9847-4e33-8456-5830a760fd16",
      "name": "Evening sun",
      "Transform3D": { "rotation": { "x": 0.00633, "y": -0.96996, "z": 0.0254, "w": 0.24184 } }
    },
    {
      "uuid": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36",
      "name": "Camera",
      "Transform3D": { "position": { "x": 0, "y": 1.6, "z": 21.6 }, "rotation": { "x": -0.02615, "y": 0.0436, "z": 0.00114, "w": 0.99871 } },
      "Camera3D": { "field_of_view": 1.08, "far": 20000, "jitter": true },
      "Exposure3D": { "mode": "fixed", "ev100": 13.75 },
      "scripts": [
        { "type": "{{Namespace}}.CameraArm", "Target": "30dba294-6d53-462c-a79f-e8802d76ae07", "Distance": 5.8 },
        { "type": "{{Namespace}}.Overview", "Place": "ee7b19d6-249c-4031-a63e-092e541e8f1d" }
      ]
    },
    {
      "uuid": "30dba294-6d53-462c-a79f-e8802d76ae07",
      "name": "Hero",
      "instance": "{{Asset:scenes/hero.json}}",
      "Transform3D": { "position": { "x": 0, "y": 0.1, "z": 15 }, "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Hero", "Camera": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36" } ],
      "connections": [
        { "on": "LightBearer.FoundOne", "to": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b", "call": "{{Namespace}}.LightCount.ShowFound", "with": { "found": { "from": "Found" } } },
        { "on": "LightBearer.FoundOne", "to": "30dba294-6d53-462c-a79f-e8802d76ae07", "call": "{{Namespace}}.Cheer.Hop" },
        { "on": "SafeGround.Fell", "to": "fa511482-fa47-4c96-bae9-c0eb88d8c5f1", "call": "{{Namespace}}.Fade.Darken" },
        { "on": "SafeGround.Fell", "to": "98018d31-10f8-46ea-9ec2-6f467fcbd0f8", "call": "AudioPlayer.Play" },
        { "on": "SafeGround.CameBack", "to": "fa511482-fa47-4c96-bae9-c0eb88d8c5f1", "call": "{{Namespace}}.Fade.Clear" },
        { "on": "SafeGround.CameBack", "to": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "call": "{{Namespace}}.CameraArm.GoBehind" }
      ]
    },
    {
      "uuid": "fbae00c8-919b-464e-8e82-b92c8189ae2d",
      "name": "Journey",
      "scripts": [ { "type": "{{Namespace}}.Journey", "Card": "b15fe5bb-b7b1-4c87-9a47-1e145a142e12", "TimeLabel": "4bf8ed4d-b2b2-421a-bab5-5dd2e758685e", "FirstButton": "984964cb-5672-423c-9ba7-c805478abe9c" } ],
      "connections": [
        { "on": "Journey.CardOpened", "to": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "call": "{{Namespace}}.CameraArm.LockMouse", "with": { "isLocked": false } },
        { "on": "Journey.CardOpened", "to": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b", "call": "{{Namespace}}.LightCount.Appear", "with": { "isThere": false } },
        { "on": "Journey.CardClosed", "to": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b", "call": "{{Namespace}}.LightCount.Appear", "with": { "isThere": true } },
        { "on": "Journey.CardClosed", "to": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "call": "{{Namespace}}.CameraArm.LockMouse", "with": { "isLocked": true } },
        { "on": "Journey.CardClosed", "to": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "call": "{{Namespace}}.Overview.ComeBack" },
        { "on": "Journey.CardClosed", "to": "30dba294-6d53-462c-a79f-e8802d76ae07", "call": "{{Namespace}}.Hero.Rest", "with": { "rests": false } },
        { "on": "Journey.CardClosed", "to": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b", "call": "{{Namespace}}.Hints.TellHowToBeginAgain" },
        { "on": "Journey.Ending", "to": "fa511482-fa47-4c96-bae9-c0eb88d8c5f1", "call": "{{Namespace}}.Fade.Darken" }
      ]
    },
    {
      "uuid": "a78c7cc3-b196-4c49-9d85-b3b56b1347bd",
      "parent": "fbae00c8-919b-464e-8e82-b92c8189ae2d",
      "name": "Wind",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Wind.wav}}", "volume_db": -20, "loop": true, "autoplay": true }
    },
    {
      "uuid": "98018d31-10f8-46ea-9ec2-6f467fcbd0f8",
      "parent": "fbae00c8-919b-464e-8e82-b92c8189ae2d",
      "name": "Fall",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/Fall.wav}}", "volume_db": -8 }
    },
    {
      "uuid": "a855bc8b-e911-44f3-a712-1cdfa7d25370",
      "parent": "fbae00c8-919b-464e-8e82-b92c8189ae2d",
      "name": "Tower lit",
      "AudioPlayer": { "clip": "{{Asset:Assets/Sounds/TowerLit.wav}}", "volume_db": -5 }
    },
    {
      "uuid": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Ground",
      "Transform3D": {}
    },
    {
      "uuid": "84184845-0eae-48a7-b120-1a32dfdd180d",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Meadow",
      "Transform3D": {},
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Meadow.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Grass", "material": "{{Asset:Assets/Materials/Grass.mat3d}}" }, { "surface": "Rock", "material": "{{Asset:Assets/Materials/Rock.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Meadow.glb}}#mesh/0" }
    },
    {
      "uuid": "f4a6b44a-6108-4b2b-b161-ea0f4f030649",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Hill",
      "Transform3D": { "position": { "x": 1, "y": 2.5, "z": -6 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Hill.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Grass", "material": "{{Asset:Assets/Materials/Grass.mat3d}}" }, { "surface": "Rock", "material": "{{Asset:Assets/Materials/Rock.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Hill.glb}}#mesh/0" }
    },
    {
      "uuid": "cf95c493-ea1b-42a9-8212-79ac4e00e9fc",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Knoll",
      "Transform3D": { "position": { "x": 4, "y": 5, "z": -11 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Knoll.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Grass", "material": "{{Asset:Assets/Materials/Grass.mat3d}}" }, { "surface": "Rock", "material": "{{Asset:Assets/Materials/Rock.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Knoll.glb}}#mesh/0" }
    },
    {
      "uuid": "01082bf1-50a9-4ba4-b5a2-9a8e901350e0",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Steps",
      "Transform3D": { "position": { "x": -3, "y": 0, "z": 7.9 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Steps.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Stone.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Steps.glb}}#mesh/0" }
    },
    {
      "uuid": "075c716f-5d42-4c4b-81ac-930df45a41d6",
      "parent": "01082bf1-50a9-4ba4-b5a2-9a8e901350e0",
      "name": "Slope for the feet",
      "Transform3D": { "position": { "x": 0, "y": 1.164, "z": -1.611 }, "rotation": { "x": 0.26724, "y": 0, "z": 0, "w": 0.96363 } },
      "Collider3D": { "extents": { "x": 1.5, "y": 0.1, "z": 2.43 }, "collision_layer": 4 }
    },
    {
      "uuid": "cbf3987b-a5c5-4e16-abb9-031f583a56be",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Ramp",
      "Transform3D": { "position": { "x": 4, "y": 2.5, "z": 1.2 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Ramp.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Grass", "material": "{{Asset:Assets/Materials/Grass.mat3d}}" }, { "surface": "Rock", "material": "{{Asset:Assets/Materials/Rock.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Ramp.glb}}#mesh/0" }
    },
    {
      "uuid": "7d2359c3-3a9a-4d6e-8e2a-042ebad0e777",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Bridge",
      "Transform3D": { "position": { "x": 19.35, "y": 0.02, "z": 3 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bridge.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Bark.mat3d}}" }, { "surface": "Rope", "material": "{{Asset:Assets/Materials/Rope.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Bridge.glb}}#mesh/0", "collision_layer": 4 }
    },
    {
      "uuid": "fb60a275-4dba-4873-8611-5f3f1a009efa",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Near islet",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": 30.95, "y": 0.15, "z": 3 } }
    },
    {
      "uuid": "f07e2810-baf1-41bc-86ab-d1007c30229a",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Far islet",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": 30.9, "y": 1.6, "z": -16.35 }, "rotation": { "x": 0, "y": 1, "z": 0, "w": 0 } }
    },
    {
      "uuid": "484dbda2-f1b9-4d32-9f7f-a78848683607",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "High islet",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": -21.1, "y": 8.4, "z": -13 } }
    },
    {
      "uuid": "8b4e874f-3b86-4e54-b73d-31bd7d4cf347",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant islet 1",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": -62, "y": 9, "z": -48 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 }, "scale": { "x": 1.8, "y": 1.8, "z": 1.8 } }
    },
    {
      "uuid": "c85f226a-70c3-46a2-8add-4cae4c389aec",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant tree 1",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -60.92, "y": 9, "z": -48.72 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 }, "scale": { "x": 1.62, "y": 1.62, "z": 1.62 } }
    },
    {
      "uuid": "a38113f9-d67f-4c72-84f0-5e69200a677d",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant islet 2",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": 52, "y": 15, "z": -66 }, "rotation": { "x": 0, "y": 0.90631, "z": 0, "w": 0.42262 }, "scale": { "x": 2.4, "y": 2.4, "z": 2.4 } }
    },
    {
      "uuid": "8722be06-ca4c-42db-9ae8-d160736bc8da",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant tree 2",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 53.44, "y": 15, "z": -66.96 }, "rotation": { "x": 0, "y": 0.90631, "z": 0, "w": 0.42262 }, "scale": { "x": 2.16, "y": 2.16, "z": 2.16 } }
    },
    {
      "uuid": "17e140cf-fd13-4684-8723-49d1ab8ac0c0",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant islet 3",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": -50, "y": -9, "z": 44 }, "rotation": { "x": 0, "y": 0.96593, "z": 0, "w": -0.25882 }, "scale": { "x": 1.3, "y": 1.3, "z": 1.3 } }
    },
    {
      "uuid": "0ce359fa-746e-4067-9fcf-e794e8f00628",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant tree 3",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -49.22, "y": -9, "z": 43.48 }, "rotation": { "x": 0, "y": 0.96593, "z": 0, "w": -0.25882 }, "scale": { "x": 1.17, "y": 1.17, "z": 1.17 } }
    },
    {
      "uuid": "d0822d6f-63a5-4575-ab91-f6545af54587",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant islet 4",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": 70, "y": -6, "z": -14 }, "rotation": { "x": 0, "y": 0.76604, "z": 0, "w": -0.64279 }, "scale": { "x": 1.6, "y": 1.6, "z": 1.6 } }
    },
    {
      "uuid": "8d0697ad-000a-46a1-9e62-a9f60eddd8ba",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant tree 4",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 70.96, "y": -6, "z": -14.64 }, "rotation": { "x": 0, "y": 0.76604, "z": 0, "w": -0.64279 }, "scale": { "x": 1.44, "y": 1.44, "z": 1.44 } }
    },
    {
      "uuid": "d314d40c-33da-4164-9a9d-2d06ba4b2398",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant islet 5",
      "instance": "{{Asset:scenes/islet.json}}",
      "Transform3D": { "position": { "x": -6, "y": 22, "z": -120 }, "rotation": { "x": 0, "y": 0.60876, "z": 0, "w": 0.79335 }, "scale": { "x": 2.6, "y": 2.6, "z": 2.6 } }
    },
    {
      "uuid": "ce54a719-412d-4c81-9f81-0b1e78f349b8",
      "parent": "e4e4eb13-8445-41db-80da-6a3cc7710380",
      "name": "Distant tree 5",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -4.44, "y": 22, "z": -121.04 }, "rotation": { "x": 0, "y": 0.60876, "z": 0, "w": 0.79335 }, "scale": { "x": 2.34, "y": 2.34, "z": 2.34 } }
    },
    {
      "uuid": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Tower",
      "Transform3D": { "position": { "x": 4, "y": 5, "z": -11 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Tower.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Stone.mat3d}}" }, { "surface": "Plaster", "material": "{{Asset:Assets/Materials/Plaster.mat3d}}" }, { "surface": "Roof", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Glass", "material": "{{Asset:Assets/Materials/Glass.mat3d}}" }, { "surface": "Gold", "material": "{{Asset:Assets/Materials/Gold.mat3d}}" }, { "surface": "Metal", "material": "{{Asset:Assets/Materials/Metal.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Window", "material": "{{Asset:Assets/Materials/Window.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Tower.glb}}#mesh/0" },
      "scripts": [ { "type": "{{Namespace}}.LampTower", "Seats": "36474852-50f1-48ff-a1b6-f5c2d784d29f" } ],
      "connections": [
        { "on": "LampTower.Got", "to": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b", "call": "{{Namespace}}.LightCount.ShowBrought", "with": { "count": { "from": "Count" } } },
        { "on": "LampTower.Lit", "to": "a855bc8b-e911-44f3-a712-1cdfa7d25370", "call": "AudioPlayer.Play" },
        { "on": "LampTower.Lit", "to": "88699505-62f9-4135-a962-51081e490d34", "call": "{{Namespace}}.Evening.Fall" },
        { "on": "LampTower.Lit", "to": "fbae00c8-919b-464e-8e82-b92c8189ae2d", "call": "{{Namespace}}.Journey.Finish" },
        { "on": "LampTower.Lit", "to": "f1281b10-c1f7-4f46-8999-a56dc4eb1b36", "call": "{{Namespace}}.Overview.Leave" },
        { "on": "LampTower.Lit", "to": "30dba294-6d53-462c-a79f-e8802d76ae07", "call": "{{Namespace}}.Hero.Rest", "with": { "rests": true } },
        { "on": "LampTower.Lit", "to": "30dba294-6d53-462c-a79f-e8802d76ae07", "call": "{{Namespace}}.Cheer.Hop", "with": { "times": 3 } },
        { "on": "LampTower.Lit", "to": "5c0962ce-d36e-4ba9-91e6-1679f4d800d2", "call": "{{Namespace}}.Turns.Begin" }
      ]
    },
    {
      "uuid": "64dfc05e-31f8-4b0a-912c-5ff66492852e",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Space round its foot",
      "Transform3D": { "position": { "x": 0, "y": 4.5, "z": 0 } },
      "Area3D": {},
      "Collider3D": { "shape": "cylinder", "radius": 5.7, "height": 11, "sensor": true, "collision_layer": 0, "collision_mask": 2 },
      "connections": [
        { "on": "Area3D.BodyEntered", "to": "149e3018-9226-4ab7-967d-6b84adf9afc3", "call": "{{Namespace}}.LampTower.Welcome", "with": { "body": { "from": "Body" } } },
        { "on": "Area3D.BodyExited", "to": "149e3018-9226-4ab7-967d-6b84adf9afc3", "call": "{{Namespace}}.LampTower.Leave", "with": { "body": { "from": "Body" } } }
      ]
    },
    {
      "uuid": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Seats",
      "Transform3D": { "position": { "x": 0, "y": 9.55, "z": 0 }, "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Speed": 0.27925 } ]
    },
    {
      "uuid": "d09ad2ab-a5c5-4f4d-a89a-c7103bb1853e",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 1",
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 2.05 } }
    },
    {
      "uuid": "97f9f0b8-f1cc-491f-a0d1-d1bab5b4f491",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 2",
      "Transform3D": { "position": { "x": 1.44957, "y": 0, "z": 1.44957 } }
    },
    {
      "uuid": "500878de-0aba-4949-811e-de619a0efb06",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 3",
      "Transform3D": { "position": { "x": 2.05, "y": 0, "z": 0 } }
    },
    {
      "uuid": "7e7b83e8-af0e-4004-85d4-2973adbc4fe2",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 4",
      "Transform3D": { "position": { "x": 1.44957, "y": 0, "z": -1.44957 } }
    },
    {
      "uuid": "401192dc-6f10-4062-9f0c-c38f5d467394",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 5",
      "Transform3D": { "position": { "x": 0.00001, "y": 0, "z": -2.05 } }
    },
    {
      "uuid": "7dc3391c-afe8-4df6-8ab0-15f7f79cd2b1",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 6",
      "Transform3D": { "position": { "x": -1.44956, "y": 0, "z": -1.44957 } }
    },
    {
      "uuid": "2225cce8-4ce8-4c48-9a5a-321d68ca287e",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 7",
      "Transform3D": { "position": { "x": -2.05, "y": 0, "z": -0.00001 } }
    },
    {
      "uuid": "38f251e6-341c-492e-acda-04d534778436",
      "parent": "36474852-50f1-48ff-a1b6-f5c2d784d29f",
      "name": "Seat 8",
      "Transform3D": { "position": { "x": -1.44958, "y": 0, "z": 1.44956 } }
    },
    {
      "uuid": "b7cd85e9-1f22-4f6c-8dd4-5aa85ef9f44c",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 1",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": 1.51867, "y": 0.95, "z": 0.80749 }, "rotation": { "x": 0, "y": 0.51504, "z": 0, "w": 0.85717 } }
    },
    {
      "uuid": "cc0d54c8-1235-44dc-84df-52c00c4a1135",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 2",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": 1.64746, "y": 1.85, "z": -0.26093 }, "rotation": { "x": 0, "y": 0.76041, "z": 0, "w": 0.64945 } }
    },
    {
      "uuid": "7a3b6418-3520-487f-b818-45544ebdd9e4",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 3",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": 1.12257, "y": 2.75, "z": -1.16245 }, "rotation": { "x": 0, "y": 0.92718, "z": 0, "w": 0.37461 } }
    },
    {
      "uuid": "8f0c8cf4-98c1-4698-a3c2-f012d5a250a9",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 4",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": 0.1906, "y": 3.65, "z": -1.55234 }, "rotation": { "x": 0, "y": 0.99813, "z": 0, "w": 0.06105 } }
    },
    {
      "uuid": "0598d340-e70e-4d03-b95c-a11675cbc1c9",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 5",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": -0.756, "y": 4.55, "z": -1.30943 }, "rotation": { "x": 0, "y": 0.96593, "z": 0, "w": -0.25882 } }
    },
    {
      "uuid": "e8252dbb-69d6-4a9d-be17-b0d8fb1130b8",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 6",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": -1.34394, "y": 5.45, "z": -0.57047 }, "rotation": { "x": 0, "y": 0.83389, "z": 0, "w": -0.55194 } }
    },
    {
      "uuid": "1da70827-3e9d-44c5-8256-6a3ce0718974",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 7",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": -1.36618, "y": 6.35, "z": 0.34063 }, "rotation": { "x": 0, "y": 0.61566, "z": 0, "w": -0.78801 } }
    },
    {
      "uuid": "d793082a-e124-4686-98ac-2004a63f0a07",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Ledge 8",
      "instance": "{{Asset:scenes/ledge.json}}",
      "Transform3D": { "position": { "x": -0.85336, "y": 7.25, "z": 1.05381 }, "rotation": { "x": 0, "y": 0.33381, "z": 0, "w": -0.94264 } }
    },
    {
      "uuid": "3d961a84-8020-4811-a7fc-f5f13a5e4b3b",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Beams",
      "Transform3D": { "position": { "x": 0, "y": 9.2, "z": 0 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 }, "scale": { "x": 0.01, "y": 0.01, "z": 0.01 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Beams.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Beam", "material": "{{Asset:Assets/Materials/Beam.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Speed": 0.31416 } ]
    },
    {
      "uuid": "a3d4c39c-c4af-4a3a-becb-aa108f702632",
      "parent": "149e3018-9226-4ab7-967d-6b84adf9afc3",
      "name": "Great flame",
      "enabled": false,
      "instance": "{{Asset:scenes/flame.json}}",
      "Transform3D": { "position": { "x": 0, "y": 9.1, "z": 0 }, "scale": { "x": 4.2, "y": 4.2, "z": 4.2 } },
      "PointLight3D": { "color": { "r": 1, "g": 0.66, "b": 0.3, "a": 1 }, "intensity": 260000, "range": 40, "radius": 0.4 }
    },
    {
      "uuid": "5c0962ce-d36e-4ba9-91e6-1679f4d800d2",
      "name": "What turns the far view",
      "Transform3D": { "position": { "x": 4, "y": 5, "z": -11 }, "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Speed": 0.02094, "Waits": true } ]
    },
    {
      "uuid": "ee7b19d6-249c-4031-a63e-092e541e8f1d",
      "parent": "5c0962ce-d36e-4ba9-91e6-1679f4d800d2",
      "name": "Far view",
      "Transform3D": { "position": { "x": 15, "y": 9.5, "z": 36 }, "rotation": { "x": -0.07816, "y": 0.08689, "z": 0.00684, "w": 0.99312 } }
    },
    {
      "uuid": "34c420cd-2a7e-4e68-a497-4e84ae097a53",
      "name": "Mill",
      "Transform3D": { "position": { "x": -15.2, "y": 0, "z": -1 }, "rotation": { "x": 0, "y": 0.15643, "z": 0, "w": 0.98769 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Mill.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Stone", "material": "{{Asset:Assets/Materials/Stone.mat3d}}" }, { "surface": "Plaster", "material": "{{Asset:Assets/Materials/Plaster.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Roof", "material": "{{Asset:Assets/Materials/Coral.mat3d}}" }, { "surface": "Bark", "material": "{{Asset:Assets/Materials/Bark.mat3d}}" }, { "surface": "Window", "material": "{{Asset:Assets/Materials/Window.mat3d}}" } ] },
      "Collider3D": { "shape": "mesh", "mesh": "{{Asset:Assets/Forms/Mill.glb}}#mesh/0" }
    },
    {
      "uuid": "088335b5-723c-43d7-bf56-8432d44efeea",
      "parent": "34c420cd-2a7e-4e68-a497-4e84ae097a53",
      "name": "Sails",
      "Transform3D": { "position": { "x": 0, "y": 8.8, "z": 2.15 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Sails.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Bark", "material": "{{Asset:Assets/Materials/Bark.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Cloth", "material": "{{Asset:Assets/Materials/Cloth.mat3d}}" }, { "surface": "Gold", "material": "{{Asset:Assets/Materials/Gold.mat3d}}" } ] },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Axis": [0, 0, 1], "Speed": -0.41888 } ]
    },
    {
      "uuid": "807fb252-f9f2-477f-828b-5b17ad01f03f",
      "name": "Spring",
      "instance": "{{Asset:scenes/spring.json}}",
      "Transform3D": { "position": { "x": -14.3, "y": 0, "z": 3.5 } }
    },
    {
      "uuid": "e71da105-f82f-4a1d-aeba-5c368cfcae0b",
      "name": "Moving things",
      "Transform3D": {}
    },
    {
      "uuid": "c361db92-90b0-46a4-82fd-b86668b43a7d",
      "parent": "e71da105-f82f-4a1d-aeba-5c368cfcae0b",
      "name": "Raft",
      "instance": "{{Asset:scenes/platform.json}}",
      "Transform3D": { "position": { "x": 30.9, "y": 0.15, "z": -2.75 }, "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Shuttle", "Way": [0, 1.45, -7.95], "TravelTime": 4.5, "WaitTime": 1.5 } ]
    },
    {
      "uuid": "2a0123a0-fbab-4bfe-9ca6-928ee244b357",
      "parent": "e71da105-f82f-4a1d-aeba-5c368cfcae0b",
      "name": "Lift",
      "instance": "{{Asset:scenes/platform.json}}",
      "Transform3D": { "position": { "x": -14.8, "y": 0.05, "z": -13 }, "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Shuttle", "Way": [0, 8.35, 0], "TravelTime": 5, "WaitTime": 1.8 } ]
    },
    {
      "uuid": "c2a2e431-2a95-4b6a-a7a9-8955a2f40f7b",
      "parent": "e71da105-f82f-4a1d-aeba-5c368cfcae0b",
      "name": "Turning beam",
      "Transform3D": { "position": { "x": 21.7, "y": 1.5, "z": -16.35 }, "interpolate": true },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Beam.glb}}#mesh/0", "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Teal", "material": "{{Asset:Assets/Materials/Teal.mat3d}}" }, { "surface": "Wood", "material": "{{Asset:Assets/Materials/Wood.mat3d}}" }, { "surface": "Glow", "material": "{{Asset:Assets/Materials/Glow.mat3d}}" } ] },
      "RigidBody3D": { "type": "kinematic" },
      "Collider3D": { "extents": { "x": 4.2, "y": 0.185, "z": 0.85 }, "offset": { "x": 0, "y": -0.185, "z": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Speed": 0.41888 } ]
    },
    {
      "uuid": "72f22b21-d036-4274-ab63-9f841b8d0961",
      "parent": "c2a2e431-2a95-4b6a-a7a9-8955a2f40f7b",
      "name": "Middle",
      "Transform3D": { "position": { "x": 0, "y": -0.24, "z": 0 } },
      "Collider3D": { "shape": "cylinder", "radius": 1.25, "height": 0.4 }
    },
    {
      "uuid": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Lights",
      "Transform3D": {}
    },
    {
      "uuid": "2d92382c-e0ef-46a9-9afd-d33343c44ef6",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 1",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": -2.2, "y": 1, "z": 10.6 } }
    },
    {
      "uuid": "ffa97e6f-a8cc-4309-993f-fef078ab183c",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 2",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": -9, "y": 4.05, "z": 11.6 } }
    },
    {
      "uuid": "90c3b9c3-9796-4272-be84-1e7326128e3e",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 3",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": 32.6, "y": 1.2, "z": 4.2 } }
    },
    {
      "uuid": "722909a3-fee8-4183-b3ac-a90492856450",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 4",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": 32.2, "y": 2.65, "z": -18 } }
    },
    {
      "uuid": "79e62567-a52c-49d0-983e-7985eba8f73d",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 5",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": 21.7, "y": 2.6, "z": -16.35 } }
    },
    {
      "uuid": "47218972-9977-4258-b6ee-d3502d01dc68",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 6",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": -23, "y": 9.4, "z": -13.4 } }
    },
    {
      "uuid": "4642053b-5e7c-462a-a14a-b9c607228684",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 7",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": -12.8, "y": 4.95, "z": -1.6 } }
    },
    {
      "uuid": "02f5638e-3027-4041-9328-4911af44b327",
      "parent": "0f2be2a0-9816-4903-b42f-664602e3677d",
      "name": "Light 8",
      "instance": "{{Asset:scenes/light.json}}",
      "Transform3D": { "position": { "x": 4, "y": 13.85, "z": -9.1 } }
    },
    {
      "uuid": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lanterns and fences",
      "Transform3D": {}
    },
    {
      "uuid": "6ac5e1c8-8907-4918-bb27-aa71919665ce",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 1",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": 2.7, "y": 0, "z": 13.6 } }
    },
    {
      "uuid": "1609410e-fd64-487d-8bf9-bd5bbc9f9e79",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 2",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": -6.2, "y": 0, "z": 9.4 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 } }
    },
    {
      "uuid": "f5ee0c88-ff2b-4df0-858b-526bca0ddc2b",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 3",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": -17, "y": 0, "z": 4.8 }, "rotation": { "x": 0, "y": 0.64279, "z": 0, "w": 0.76604 } }
    },
    {
      "uuid": "55a8f62b-8b7b-4eb0-a0a8-6a81d6f2015e",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 4",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": 9.4, "y": 0, "z": 7.2 }, "rotation": { "x": 0, "y": 0.86603, "z": 0, "w": 0.5 } }
    },
    {
      "uuid": "1c97922a-5e56-43b6-91e3-cfb423fa6812",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 5",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": 17.6, "y": 0, "z": 5.1 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": 0.17365 } }
    },
    {
      "uuid": "912b7fd5-b57b-491a-92f5-562ebb85680e",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 6",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": -4.4, "y": 2.5, "z": 1.6 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 } }
    },
    {
      "uuid": "bdadacdf-3dd9-4f37-9a37-2cd79fcfa4ba",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 7",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": 6.6, "y": 2.5, "z": 0.6 }, "rotation": { "x": 0, "y": 0.86603, "z": 0, "w": -0.5 } }
    },
    {
      "uuid": "af6686e3-20a5-4ad0-b047-8b83c130d008",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Lantern 8",
      "instance": "{{Asset:scenes/lantern.json}}",
      "Transform3D": { "position": { "x": 6.4, "y": 5, "z": -7.6 }, "rotation": { "x": 0, "y": 0.64279, "z": 0, "w": -0.76604 } }
    },
    {
      "uuid": "16e4d4ec-6e63-4abf-92c1-d5ff21be82bf",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Fence 1",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -8.2, "y": 0, "z": 16.2 }, "rotation": { "x": 0, "y": 0.24192, "z": 0, "w": 0.9703 } }
    },
    {
      "uuid": "da2873d8-a6ad-4d15-a68b-65f9e8a97f21",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Fence 2",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": -6.1, "y": 0, "z": 17.3 }, "rotation": { "x": 0, "y": 0.12187, "z": 0, "w": 0.99255 } }
    },
    {
      "uuid": "3be5bcb8-01d8-43df-98f0-c884af611327",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Fence 3",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 4.2, "y": 0, "z": 18.2 }, "rotation": { "x": 0, "y": -0.08716, "z": 0, "w": 0.99619 } }
    },
    {
      "uuid": "d8079d8e-74d9-4207-a83f-1235c44be5a3",
      "parent": "3e8b07ba-a7af-4794-9377-86c8f7f1e7d7",
      "name": "Fence 4",
      "instance": "{{Asset:scenes/fence.json}}",
      "Transform3D": { "position": { "x": 6.55, "y": 0, "z": 18.6 }, "rotation": { "x": 0, "y": -0.24192, "z": 0, "w": 0.9703 } }
    },
    {
      "uuid": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rocks",
      "Transform3D": {}
    },
    {
      "uuid": "67aa337d-bd1c-498b-8aae-50caf046ba4e",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 1",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -6.6, "y": 0.1, "z": 12.2 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 }, "scale": { "x": 1.25, "y": 1.1, "z": 1.2 } }
    },
    {
      "uuid": "ccc0926f-1fec-4e8a-9d8c-adc2d4f11f60",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 2",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -9.1, "y": 0.1, "z": 12.6 }, "rotation": { "x": 0, "y": 0.90631, "z": 0, "w": 0.42262 }, "scale": { "x": 1.5, "y": 2.3625, "z": 1.5 } }
    },
    {
      "uuid": "9e848f4d-2b1c-4e06-bed3-2bd376cb0a22",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 3",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -9, "y": 0.2, "z": 11.2 }, "rotation": { "x": 0, "y": 0.81915, "z": 0, "w": -0.57358 }, "scale": { "x": 1.55, "y": 3.45, "z": 1.5 } }
    },
    {
      "uuid": "aa852ee5-0674-45fc-9184-9cf2eff664bc",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock between",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -7.25, "y": 0, "z": 10.8 }, "rotation": { "x": 0, "y": 0.42262, "z": 0, "w": 0.90631 }, "scale": { "x": 0.95, "y": 0.75, "z": 0.9 } }
    },
    {
      "uuid": "3fcbedf1-5c21-4ef9-8738-b8a3e57b2cad",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 4",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 11.5, "y": 0, "z": 9.6 }, "rotation": { "x": 0, "y": 0.57358, "z": 0, "w": 0.81915 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "5b2c7c69-9388-45fb-b4c2-50f577fc56f0",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 5",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 13.2, "y": -0.1, "z": 8.8 }, "rotation": { "x": 0, "y": 0.99619, "z": 0, "w": 0.08716 }, "scale": { "x": 0.6, "y": 0.6, "z": 0.6 } }
    },
    {
      "uuid": "1adf0646-7a22-4837-a450-3c9e35937c01",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 6",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -17.2, "y": 0, "z": 6.3 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 }, "scale": { "x": 1.2, "y": 1.2, "z": 1.2 } }
    },
    {
      "uuid": "d20a31b4-2ec2-473f-bedf-66027d6301e7",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 7",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 12.4, "y": 0, "z": -10.2 }, "rotation": { "x": 0, "y": 0.5, "z": 0, "w": -0.86603 }, "scale": { "x": 1.5, "y": 1.5, "z": 1.5 } }
    },
    {
      "uuid": "47869b73-e1f6-4096-9fc0-9cf08ec8cd0b",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 8",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 13.9, "y": -0.1, "z": -8.6 }, "rotation": { "x": 0, "y": 0.08716, "z": 0, "w": 0.99619 }, "scale": { "x": 0.7, "y": 0.7, "z": 0.7 } }
    },
    {
      "uuid": "198c9573-ca5b-4636-ade1-7a177891595e",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 9",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -5.6, "y": 2.4, "z": -13.6 }, "rotation": { "x": 0, "y": 0.70711, "z": 0, "w": 0.70711 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "8289c5fd-bfd6-42e0-885d-fe31d56e7501",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 10",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 8.6, "y": 2.45, "z": -2.6 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 }, "scale": { "x": 0.7, "y": 0.7, "z": 0.7 } }
    },
    {
      "uuid": "df8802c2-7bf4-4f83-9a10-e5007319e84a",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 11",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 33.9, "y": 0.1, "z": 1.4 }, "rotation": { "x": 0, "y": 0.5, "z": 0, "w": 0.86603 }, "scale": { "x": 0.7, "y": 0.7, "z": 0.7 } }
    },
    {
      "uuid": "cae6c4df-ff6f-4aa4-9ad5-fa56e2e06be6",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 12",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": 28.6, "y": 1.5, "z": -18.8 }, "rotation": { "x": 0, "y": 0.5, "z": 0, "w": 0.86603 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "59094b0d-f12d-452e-aa6a-d4d9f4b0bfcb",
      "parent": "6490136b-4003-4e67-ac21-f516e4b7bc78",
      "name": "Rock 13",
      "instance": "{{Asset:scenes/rock.json}}",
      "Transform3D": { "position": { "x": -19.6, "y": 8.3, "z": -15.9 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": 0.17365 }, "scale": { "x": 0.75, "y": 0.75, "z": 0.75 } }
    },
    {
      "uuid": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Clouds",
      "Transform3D": { "interpolate": true },
      "scripts": [ { "type": "{{Namespace}}.Turns", "Speed": 0.00611 } ]
    },
    {
      "uuid": "aead76ee-08d4-4e3e-825e-2ffd201af7fa",
      "name": "Sea of clouds",
      "Transform3D": { "position": { "x": 0, "y": -48, "z": 0 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/CloudSea.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Cloud sea.mat3d}}" } ] }
    },
    {
      "uuid": "a40daa03-9f5f-474e-941f-1e4ee53a00cd",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 1",
      "Transform3D": { "position": { "x": 34, "y": -19, "z": 20 }, "scale": { "x": 12, "y": 7.44, "z": 12 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "860d05db-7032-444f-b672-ee88667aca9d",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 2",
      "Transform3D": { "position": { "x": -31, "y": -21, "z": 22 }, "rotation": { "x": 0, "y": 0.4462, "z": 0, "w": 0.89493 }, "scale": { "x": 13, "y": 8.06, "z": 13 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "8ff1d476-03f5-4f91-ac61-5e96cff6cdb1",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 3",
      "Transform3D": { "position": { "x": 8, "y": -22, "z": -34 }, "rotation": { "x": 0, "y": 0.79864, "z": 0, "w": 0.60182 }, "scale": { "x": 16, "y": 9.92, "z": 16 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "478c8d26-46c2-48e8-99a7-b17b2870a363",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 4",
      "Transform3D": { "position": { "x": 44, "y": -21, "z": -24 }, "rotation": { "x": 0, "y": 0.98325, "z": 0, "w": 0.18224 }, "scale": { "x": 10, "y": 6.2, "z": 10 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "5148888d-1061-403c-b67f-fa5205b75e82",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 5",
      "Transform3D": { "position": { "x": -44, "y": -9, "z": -20 }, "rotation": { "x": 0, "y": 0.96126, "z": 0, "w": -0.27564 }, "scale": { "x": 10, "y": 6.2, "z": 10 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "7cc27f7e-f77f-4b6a-9850-8087cf4859c3",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 6",
      "Transform3D": { "position": { "x": -20, "y": -23, "z": -36 }, "rotation": { "x": 0, "y": 0.73728, "z": 0, "w": -0.67559 }, "scale": { "x": 12, "y": 7.44, "z": 12 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "b92850c2-3cb7-4954-b3dd-58017dc74699",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 7",
      "Transform3D": { "position": { "x": 22, "y": -23, "z": 44 }, "rotation": { "x": 0, "y": 0.35837, "z": 0, "w": -0.93358 }, "scale": { "x": 14, "y": 8.68, "z": 14 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "7b4d115b-8194-4849-b8fe-27d5a6a042fe",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 8",
      "Transform3D": { "position": { "x": -141, "y": 22, "z": -119 }, "rotation": { "x": 0, "y": -0.09585, "z": 0, "w": -0.9954 }, "scale": { "x": 22, "y": 13.64, "z": 22 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "31a076d1-7447-42e5-b927-34c2abadeab2",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 9",
      "Transform3D": { "position": { "x": 108, "y": 34, "z": -144 }, "rotation": { "x": 0, "y": -0.52992, "z": 0, "w": -0.84805 }, "scale": { "x": 28, "y": 17.36, "z": 28 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "c37f624e-812d-4019-8596-f3045375680e",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 10",
      "Transform3D": { "position": { "x": -38, "y": 44, "z": -186 }, "rotation": { "x": 0, "y": -0.85264, "z": 0, "w": -0.5225 }, "scale": { "x": 30, "y": 18.6, "z": 30 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "52d68d55-ba47-4193-898f-4d3aa80c63d4",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 11",
      "Transform3D": { "position": { "x": 168, "y": 14, "z": 24 }, "rotation": { "x": 0, "y": -0.99619, "z": 0, "w": -0.08716 }, "scale": { "x": 25, "y": 15.5, "z": 25 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "27453545-c55e-41fc-9b28-3fd2e5e07fb8",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 12",
      "Transform3D": { "position": { "x": -172, "y": 10, "z": 28 }, "rotation": { "x": 0, "y": -0.93042, "z": 0, "w": 0.3665 }, "scale": { "x": 22, "y": 13.64, "z": 22 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "16976342-1fe1-4216-9376-3b34845e669f",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 13",
      "Transform3D": { "position": { "x": 68, "y": -13, "z": 68 }, "rotation": { "x": 0, "y": -0.66913, "z": 0, "w": 0.74314 }, "scale": { "x": 15, "y": 9.3, "z": 15 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Puff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "8b59cd33-bbd4-4f00-9a9c-52a9703a5c7a",
      "parent": "3c5ceac9-d207-454b-aefd-b81ef49ea072",
      "name": "Cloud 14",
      "Transform3D": { "position": { "x": -69, "y": -16, "z": 83 }, "rotation": { "x": 0, "y": -0.26724, "z": 0, "w": 0.96363 }, "scale": { "x": 16, "y": 9.92, "z": 16 } },
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/LongPuff.glb}}#mesh/0", "cast_shadow": false, "gi_mode": "off" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Cloud", "material": "{{Asset:Assets/Materials/Puff.mat3d}}" } ] }
    },
    {
      "uuid": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Plants",
      "Transform3D": {}
    },
    {
      "uuid": "86b63c51-1351-4c10-bff0-e8f6f7955622",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 1",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -15.4, "y": 0, "z": 9.2 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "80616218-84eb-440c-9287-32f214302090",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 2",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -13, "y": 0, "z": 11.6 }, "rotation": { "x": 0, "y": 0.64279, "z": 0, "w": 0.76604 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "907f7501-7ec9-47bd-8aec-18c97725f07b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 3",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 9.2, "y": 0, "z": 13.6 }, "rotation": { "x": 0, "y": 0.93969, "z": 0, "w": 0.34202 }, "scale": { "x": 1.15, "y": 1.15, "z": 1.15 } }
    },
    {
      "uuid": "773e2c92-3732-405b-90d5-aed584b350f4",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 4",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 14.6, "y": 0, "z": 7.4 }, "rotation": { "x": 0, "y": 0.93969, "z": 0, "w": -0.34202 }, "scale": { "x": 0.95, "y": 0.95, "z": 0.95 } }
    },
    {
      "uuid": "90203dc8-81e2-4ecd-adb3-128f07bc5de9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 5",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 6.2, "y": 0, "z": 16.2 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 }, "scale": { "x": 0.85, "y": 0.85, "z": 0.85 } }
    },
    {
      "uuid": "ff56cedc-560e-43d2-872b-38adbc4989ca",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 6",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 15.8, "y": 0, "z": -4.2 }, "rotation": { "x": 0, "y": 0.5, "z": 0, "w": -0.86603 }, "scale": { "x": 1.2, "y": 1.2, "z": 1.2 } }
    },
    {
      "uuid": "9756c4ae-7d14-483c-8d31-b426791da4be",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 7",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 13.2, "y": 0, "z": -14.4 }, "rotation": { "x": 0, "y": 0.99619, "z": 0, "w": -0.08716 } }
    },
    {
      "uuid": "2f4624b0-142a-45e0-8ce7-33ff766a5fea",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 8",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -8.4, "y": 2.5, "z": -9.4 }, "rotation": { "x": 0, "y": 0.5, "z": 0, "w": 0.86603 }, "scale": { "x": 1.05, "y": 1.05, "z": 1.05 } }
    },
    {
      "uuid": "28c6ee25-ee79-4a4a-bc39-9590c293fc70",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 9",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -6.2, "y": 2.5, "z": -2.4 }, "rotation": { "x": 0, "y": 0.76604, "z": 0, "w": -0.64279 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "465448f7-cd62-4ba0-9089-66e8fe4e8d0d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 10",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 9.6, "y": 2.5, "z": -6.6 }, "rotation": { "x": 0, "y": 0.81915, "z": 0, "w": 0.57358 }, "scale": { "x": 0.95, "y": 0.95, "z": 0.95 } }
    },
    {
      "uuid": "81f61874-7777-4cd1-8883-b0e619267440",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 11",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -17.8, "y": 0, "z": -6.6 }, "rotation": { "x": 0, "y": 0.13053, "z": 0, "w": 0.99144 } }
    },
    {
      "uuid": "e9012dc7-a790-4f1a-b941-d8f5c4c8f525",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 12",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -10.6, "y": 0, "z": -15.2 }, "rotation": { "x": 0, "y": 0.76604, "z": 0, "w": 0.64279 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "19d232fc-d4f7-4806-9383-fb2b7562d75d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 13",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 33.6, "y": 0.15, "z": 5.4 }, "rotation": { "x": 0, "y": 0.38268, "z": 0, "w": 0.92388 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "6677ec12-eddd-4284-a511-23b6fa4b1305",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 14",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": 29.2, "y": 1.6, "z": -14.2 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 }, "scale": { "x": 0.95, "y": 0.95, "z": 0.95 } }
    },
    {
      "uuid": "ddd6d9f1-1dba-4361-8e89-6ef80260a002",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Tree 15",
      "instance": "{{Asset:scenes/tree.json}}",
      "Transform3D": { "position": { "x": -23.8, "y": 8.4, "z": -10.6 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": -0.96593 }, "scale": { "x": 0.95, "y": 0.95, "z": 0.95 } }
    },
    {
      "uuid": "98b88334-167b-4240-9738-3feea1d8f913",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 1",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 5.2, "y": 0, "z": 10.6 } }
    },
    {
      "uuid": "9b8b89e0-fd90-4c4d-acfa-9dc20354a7f8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 2",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 6.4, "y": 0, "z": 9.9 }, "rotation": { "x": 0, "y": 0.76604, "z": 0, "w": 0.64279 }, "scale": { "x": 0.7, "y": 0.7, "z": 0.7 } }
    },
    {
      "uuid": "23c16954-b8a7-47c1-94a3-af88e3d7999e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 3",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": -14.6, "y": 0, "z": 8.4 }, "rotation": { "x": 0, "y": 0.34202, "z": 0, "w": 0.93969 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "07993d1a-ce96-47f9-8aaf-a1756a9adfc8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 4",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 10.2, "y": 0, "z": 12.6 }, "rotation": { "x": 0, "y": 0.08716, "z": 0, "w": 0.99619 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "54d4ecea-f457-4111-9ea4-64b04adad0d9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 5",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 15.2, "y": 0, "z": -2.6 }, "rotation": { "x": 0, "y": 0.57358, "z": 0, "w": 0.81915 }, "scale": { "x": 1.1, "y": 1.1, "z": 1.1 } }
    },
    {
      "uuid": "8c253f73-c644-4428-a245-603094bda011",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 6",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": -7.2, "y": 2.5, "z": -8.4 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": -0.17365 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "e923479a-9849-4778-bc22-a403d0d9f116",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 7",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 8.8, "y": 2.5, "z": -5.4 }, "rotation": { "x": 0, "y": 0.90631, "z": 0, "w": 0.42262 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "f2ef5787-e7ce-4632-be70-384296cdbf4d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 8",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": -6.3, "y": 0, "z": 5.4 }, "rotation": { "x": 0, "y": 0.17365, "z": 0, "w": 0.98481 } }
    },
    {
      "uuid": "50b66600-4a7b-4f24-b36d-8a655e40c540",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 9",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": -7.4, "y": 0, "z": 4.4 }, "rotation": { "x": 0, "y": 0.81915, "z": 0, "w": -0.57358 }, "scale": { "x": 0.7, "y": 0.7, "z": 0.7 } }
    },
    {
      "uuid": "421fbe37-4048-4275-b7a4-a9d090fec98f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 10",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 0.9, "y": 5, "z": -13.6 }, "rotation": { "x": 0, "y": 0.25882, "z": 0, "w": 0.96593 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "27ea7d9a-f879-4596-87a2-5a32aa3cbfac",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 11",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": 7.4, "y": 5, "z": -13.4 }, "rotation": { "x": 0, "y": 0.98481, "z": 0, "w": 0.17365 }, "scale": { "x": 0.9, "y": 0.9, "z": 0.9 } }
    },
    {
      "uuid": "3105e338-eede-4dae-af0a-9ddf7e67b5f2",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Bush 12",
      "instance": "{{Asset:scenes/bush.json}}",
      "Transform3D": { "position": { "x": -11.4, "y": 0, "z": -14 }, "rotation": { "x": 0, "y": 0.64279, "z": 0, "w": 0.76604 }, "scale": { "x": 0.8, "y": 0.8, "z": 0.8 } }
    },
    {
      "uuid": "560d9327-d14c-496e-8bee-584717b98380",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 1",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 11.46473, "y": 0, "z": 11.27962 }, "rotation": { "x": 0, "y": 0.03158, "z": 0, "w": 0.9995 }, "scale": { "x": 0.88734, "y": 0.88734, "z": 0.88734 } }
    },
    {
      "uuid": "b0628886-cdf0-4044-8575-c8b820ab3383",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 2",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -14.79542, "y": 0, "z": 7.03371 }, "rotation": { "x": 0, "y": 0.99471, "z": 0, "w": -0.10274 }, "scale": { "x": 1.20513, "y": 1.20513, "z": 1.20513 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "47c30a2d-8df8-4d81-8306-de9f7e26f50b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 3",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 0.55449, "y": 0, "z": 7.92527 }, "rotation": { "x": 0, "y": 0.89424, "z": 0, "w": 0.4476 }, "scale": { "x": 1.04411, "y": 1.04411, "z": 1.04411 } }
    },
    {
      "uuid": "5c680ffa-cb1b-4122-a2a9-79e1e17ea4d6",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 4",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 8.51123, "y": 0, "z": 13.39671 }, "rotation": { "x": 0, "y": 0.09802, "z": 0, "w": 0.99518 }, "scale": { "x": 0.92119, "y": 0.92119, "z": 0.92119 } }
    },
    {
      "uuid": "dbbd8c78-d887-4fc3-98a9-6e3372e6f2c0",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 5",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 14.34931, "y": 0, "z": -2.79531 }, "rotation": { "x": 0, "y": 0.00141, "z": 0, "w": 1 }, "scale": { "x": 0.97747, "y": 0.97747, "z": 0.97747 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "64ae0bf4-8dab-440a-bc5e-bc68f29e5831",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 6",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 11.54981, "y": 0, "z": 1.53492 }, "rotation": { "x": 0, "y": 0.87043, "z": 0, "w": -0.49229 }, "scale": { "x": 0.98248, "y": 0.98248, "z": 0.98248 } }
    },
    {
      "uuid": "74c0841d-a6a7-419a-812c-b12a03b6cf26",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 7",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -8.70154, "y": 0, "z": 3.38014 }, "rotation": { "x": 0, "y": 0.63907, "z": 0, "w": -0.76915 }, "scale": { "x": 0.87665, "y": 0.87665, "z": 0.87665 } }
    },
    {
      "uuid": "785c9ac3-66a0-4524-9092-141bc9bd5dcf",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 8",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 7.75513, "y": 0, "z": 8.23808 }, "rotation": { "x": 0, "y": 0.90212, "z": 0, "w": -0.43148 }, "scale": { "x": 1.20953, "y": 1.20953, "z": 1.20953 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "0a564ccb-1ae8-4ecf-be32-0fdba25d1f97",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 9",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 5.04798, "y": 0, "z": 16.98783 }, "rotation": { "x": 0, "y": 0.67373, "z": 0, "w": 0.73898 }, "scale": { "x": 0.98623, "y": 0.98623, "z": 0.98623 } }
    },
    {
      "uuid": "39a87dc4-307b-4af8-bd94-e8e24629139b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 10",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 3.78382, "y": 0, "z": 6.67961 }, "rotation": { "x": 0, "y": 0.28584, "z": 0, "w": -0.95828 }, "scale": { "x": 0.89222, "y": 0.89222, "z": 0.89222 } }
    },
    {
      "uuid": "f1546a05-257c-41af-aeb5-3e639c48b383",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 11",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -10.87367, "y": 0, "z": 11.36697 }, "rotation": { "x": 0, "y": 0.25447, "z": 0, "w": 0.96708 }, "scale": { "x": 1.17841, "y": 1.17841, "z": 1.17841 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "69bbcdc1-f1ec-429d-9b8b-2b47edbf27b5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 12",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 3.23194, "y": 0, "z": 11.82618 }, "rotation": { "x": 0, "y": 0.92965, "z": 0, "w": 0.36843 }, "scale": { "x": 0.97596, "y": 0.97596, "z": 0.97596 } }
    },
    {
      "uuid": "7f0ee339-47ac-4979-804e-755b366909cb",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 13",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -5.23499, "y": 0, "z": 16.51508 }, "rotation": { "x": 0, "y": 0.69668, "z": 0, "w": -0.71738 }, "scale": { "x": 1.1025, "y": 1.1025, "z": 1.1025 } }
    },
    {
      "uuid": "853d6e35-18d6-4f8c-9802-f593e09d0254",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 14",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -4.50509, "y": 2.5, "z": -5.09926 }, "rotation": { "x": 0, "y": 0.73338, "z": 0, "w": -0.67982 }, "scale": { "x": 0.98067, "y": 0.98067, "z": 0.98067 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "39c9f355-a7eb-4827-8122-c7677bbc0f05",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 15",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 0.39335, "y": 2.5, "z": -2.56036 }, "rotation": { "x": 0, "y": 0.77246, "z": 0, "w": -0.63506 }, "scale": { "x": 1.06314, "y": 1.06314, "z": 1.06314 } }
    },
    {
      "uuid": "7f3d3628-3720-4d27-a9a8-094db79a7685",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 16",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 7.3881, "y": 2.5, "z": -0.49194 }, "rotation": { "x": 0, "y": 0.05422, "z": 0, "w": 0.99853 }, "scale": { "x": 0.99391, "y": 0.99391, "z": 0.99391 } }
    },
    {
      "uuid": "a24f15ef-8751-427c-a4b1-0a085ebf2432",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 17",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 29.70858, "y": 0.15, "z": 3.36555 }, "rotation": { "x": 0, "y": 0.59612, "z": 0, "w": -0.80289 }, "scale": { "x": 0.9012, "y": 0.9012, "z": 0.9012 } },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Blades", "material": "{{Asset:Assets/Materials/Blades.mat3d}}" }, { "surface": "Petals", "material": "{{Asset:Assets/Materials/Red petals.mat3d}}" }, { "surface": "Hearts", "material": "{{Asset:Assets/Materials/Hearts.mat3d}}" } ] }
    },
    {
      "uuid": "1c6b3716-ca27-46ac-b6c1-a5616354c9e1",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 18",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": 30.86768, "y": 1.6, "z": -15.17518 }, "rotation": { "x": 0, "y": 0.95906, "z": 0, "w": -0.2832 }, "scale": { "x": 0.90751, "y": 0.90751, "z": 0.90751 } }
    },
    {
      "uuid": "0114a3da-21b3-4145-9a51-5bf88b37f28f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Flowers 19",
      "instance": "{{Asset:scenes/flowers.json}}",
      "Transform3D": { "position": { "x": -21.37356, "y": 8.4, "z": -14.0594 }, "rotation": { "x": 0, "y": 0.59829, "z": 0, "w": -0.80128 }, "scale": { "x": 1.15758, "y": 1.15758, "z": 1.15758 } }
    },
    {
      "uuid": "5a637cfb-4311-47bc-b9ea-dbc0182ccf9e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 1",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 13.09023, "y": 0, "z": -10.08631 }, "rotation": { "x": 0, "y": 0.88236, "z": 0, "w": -0.47057 }, "scale": { "x": 1.24951, "y": 1.24951, "z": 1.24951 } }
    },
    {
      "uuid": "99708921-6af9-4a29-949c-b45a15c13703",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 2",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 12.92395, "y": 0, "z": 9.7996 }, "rotation": { "x": 0, "y": 0.54212, "z": 0, "w": -0.8403 }, "scale": { "x": 1.03297, "y": 1.03297, "z": 1.03297 } }
    },
    {
      "uuid": "782f0279-4c36-41c3-9f3b-8021d3c3ad9b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 3",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 4.92511, "y": 0, "z": 11.71514 }, "rotation": { "x": 0, "y": 0.25978, "z": 0, "w": 0.96567 }, "scale": { "x": 1.22606, "y": 1.22606, "z": 1.22606 } }
    },
    {
      "uuid": "4b83bc1a-3732-49be-a9ad-f37b99605b06",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 4",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.97749, "y": 0, "z": 13.71466 }, "rotation": { "x": 0, "y": 0.86578, "z": 0, "w": 0.50042 }, "scale": { "x": 1.2423, "y": 1.2423, "z": 1.2423 } }
    },
    {
      "uuid": "e7670cd1-f796-4892-841e-fe6ce4d77ade",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 5",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.12424, "y": 0, "z": -7.23717 }, "rotation": { "x": 0, "y": 0.19249, "z": 0, "w": 0.9813 }, "scale": { "x": 0.99935, "y": 0.99935, "z": 0.99935 } }
    },
    {
      "uuid": "1883c028-5fcd-401a-8a49-163816071208",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 6",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 12.6763, "y": 0, "z": 0.06801 }, "rotation": { "x": 0, "y": 0.98173, "z": 0, "w": 0.1903 }, "scale": { "x": 1.0979, "y": 1.0979, "z": 1.0979 } }
    },
    {
      "uuid": "361379ae-ad85-44ca-88f1-444ccedf8efb",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 7",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.39983, "y": 0, "z": 0.38303 }, "rotation": { "x": 0, "y": 0.37198, "z": 0, "w": -0.92824 }, "scale": { "x": 0.8996, "y": 0.8996, "z": 0.8996 } }
    },
    {
      "uuid": "72f03fca-fa68-418f-9229-39d2f2325e9b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 8",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.66594, "y": 0, "z": -3.33846 }, "rotation": { "x": 0, "y": 0.33989, "z": 0, "w": 0.94047 }, "scale": { "x": 0.95537, "y": 0.95537, "z": 0.95537 } }
    },
    {
      "uuid": "5d1c8b02-bef4-4c54-8eac-ab48c3b73a72",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 9",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -8.29034, "y": 0, "z": 10.61418 }, "rotation": { "x": 0, "y": 0.73893, "z": 0, "w": -0.67378 }, "scale": { "x": 1.24624, "y": 1.24624, "z": 1.24624 } }
    },
    {
      "uuid": "c2664c8f-0488-4d9b-a0de-531df3100210",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 10",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.6217, "y": 0, "z": 8.32509 }, "rotation": { "x": 0, "y": 0.95374, "z": 0, "w": -0.30063 }, "scale": { "x": 1.19907, "y": 1.19907, "z": 1.19907 } }
    },
    {
      "uuid": "0285ef4f-f56c-4b9b-a720-3b3c435ff001",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 11",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.22666, "y": 0, "z": -4.95619 }, "rotation": { "x": 0, "y": 0.90985, "z": 0, "w": -0.41494 }, "scale": { "x": 1.06067, "y": 1.06067, "z": 1.06067 } }
    },
    {
      "uuid": "b89fd48d-d461-4cce-9076-82dadec00c70",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 12",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 11.13532, "y": 0, "z": 9.74998 }, "rotation": { "x": 0, "y": 0.9959, "z": 0, "w": -0.09047 }, "scale": { "x": 0.98574, "y": 0.98574, "z": 0.98574 } }
    },
    {
      "uuid": "87afc6c7-eec1-48dc-bc26-a623adb2d891",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 13",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -10.6186, "y": 0, "z": 1.25615 }, "rotation": { "x": 0, "y": 0.25367, "z": 0, "w": -0.96729 }, "scale": { "x": 1.08998, "y": 1.08998, "z": 1.08998 } }
    },
    {
      "uuid": "ea60cd1e-ce15-44e1-a0d4-01b6cd780ccf",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 14",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.21275, "y": 0, "z": -5.01479 }, "rotation": { "x": 0, "y": 0.7381, "z": 0, "w": 0.6747 }, "scale": { "x": 0.88417, "y": 0.88417, "z": 0.88417 } }
    },
    {
      "uuid": "77803d75-48b0-4ee0-8a67-73209557ad1c",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 15",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 9.55534, "y": 0, "z": 11.47714 }, "rotation": { "x": 0, "y": 0.95043, "z": 0, "w": 0.31094 }, "scale": { "x": 1.03383, "y": 1.03383, "z": 1.03383 } }
    },
    {
      "uuid": "5d7c085f-f2c2-4765-af02-199c4b5a14c5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 16",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.13009, "y": 0, "z": 14.26988 }, "rotation": { "x": 0, "y": 0.93153, "z": 0, "w": -0.36366 }, "scale": { "x": 0.97775, "y": 0.97775, "z": 0.97775 } }
    },
    {
      "uuid": "4203c79e-c847-4de9-8195-21fed0410b8f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 17",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.2587, "y": 0, "z": 7.29248 }, "rotation": { "x": 0, "y": 0.00115, "z": 0, "w": 1 }, "scale": { "x": 1.03989, "y": 1.03989, "z": 1.03989 } }
    },
    {
      "uuid": "5ab3941f-cada-42b7-85c6-c333e868effd",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 18",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.20116, "y": 0, "z": 11.25043 }, "rotation": { "x": 0, "y": 0.84625, "z": 0, "w": 0.53278 }, "scale": { "x": 1.12756, "y": 1.12756, "z": 1.12756 } }
    },
    {
      "uuid": "4d261933-e134-4099-a86d-71217e5cbc55",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 19",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -12.37683, "y": 0, "z": -9.85577 }, "rotation": { "x": 0, "y": 0.24072, "z": 0, "w": -0.9706 }, "scale": { "x": 1.1754, "y": 1.1754, "z": 1.1754 } }
    },
    {
      "uuid": "cbb952f1-2171-4fc1-a1c4-f34d33c6231e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 20",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 6.10963, "y": 0, "z": 15.70732 }, "rotation": { "x": 0, "y": 0.65595, "z": 0, "w": 0.75481 }, "scale": { "x": 1.08373, "y": 1.08373, "z": 1.08373 } }
    },
    {
      "uuid": "49b2095c-3107-445a-baae-8b288457c1b0",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 21",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -7.25855, "y": 0, "z": 16.28296 }, "rotation": { "x": 0, "y": 0.67416, "z": 0, "w": 0.73858 }, "scale": { "x": 1.13782, "y": 1.13782, "z": 1.13782 } }
    },
    {
      "uuid": "cb8c441c-21ee-4448-b8f9-2a46287cd306",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 22",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 9.53079, "y": 0, "z": 8.88281 }, "rotation": { "x": 0, "y": 0.72445, "z": 0, "w": -0.68932 }, "scale": { "x": 1.13268, "y": 1.13268, "z": 1.13268 } }
    },
    {
      "uuid": "44eb08a7-9868-4a77-a14c-1a69eac8ac67",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 23",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 3.60906, "y": 0, "z": 15.42466 }, "rotation": { "x": 0, "y": 0.90234, "z": 0, "w": 0.43102 }, "scale": { "x": 0.8912, "y": 0.8912, "z": 0.8912 } }
    },
    {
      "uuid": "a671f4b5-b489-4ec1-8e0a-749fbd59bdcd",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 24",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -5.2304, "y": 0, "z": 13.6873 }, "rotation": { "x": 0, "y": 0.4259, "z": 0, "w": 0.90477 }, "scale": { "x": 1.06594, "y": 1.06594, "z": 1.06594 } }
    },
    {
      "uuid": "8051798d-c89e-4428-9adb-7e2e3375a1b2",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 25",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.35396, "y": 0, "z": -6.61723 }, "rotation": { "x": 0, "y": 0.73464, "z": 0, "w": 0.67846 }, "scale": { "x": 0.86687, "y": 0.86687, "z": 0.86687 } }
    },
    {
      "uuid": "5f342011-1139-48c2-8a54-90cca40342e3",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 26",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 6.18289, "y": 0, "z": 12.68719 }, "rotation": { "x": 0, "y": 0.72381, "z": 0, "w": -0.69 }, "scale": { "x": 0.87433, "y": 0.87433, "z": 0.87433 } }
    },
    {
      "uuid": "a8603b6f-3e19-4abc-952a-99b2db514227",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 27",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 7.50034, "y": 0, "z": 11.39695 }, "rotation": { "x": 0, "y": 0.90977, "z": 0, "w": 0.41511 }, "scale": { "x": 0.85699, "y": 0.85699, "z": 0.85699 } }
    },
    {
      "uuid": "498336ae-b4b8-464f-accf-db2f099fc00f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 28",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.78648, "y": 0, "z": 8.04218 }, "rotation": { "x": 0, "y": 0.75564, "z": 0, "w": -0.65498 }, "scale": { "x": 1.00649, "y": 1.00649, "z": 1.00649 } }
    },
    {
      "uuid": "c85b1497-1029-4221-b388-0c2bfe9925db",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 29",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -16.94784, "y": 0, "z": 1.39944 }, "rotation": { "x": 0, "y": 0.04744, "z": 0, "w": 0.99887 }, "scale": { "x": 1.1921, "y": 1.1921, "z": 1.1921 } }
    },
    {
      "uuid": "630b4d14-ae50-477c-9076-f11f655accfa",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 30",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.13779, "y": 0, "z": -10.88267 }, "rotation": { "x": 0, "y": 0.9464, "z": 0, "w": -0.32299 }, "scale": { "x": 1.14767, "y": 1.14767, "z": 1.14767 } }
    },
    {
      "uuid": "4d486efa-0086-4000-94c2-06dbed9fff05",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 31",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -14.80993, "y": 0, "z": -4.62577 }, "rotation": { "x": 0, "y": 0.06154, "z": 0, "w": -0.9981 }, "scale": { "x": 1.20864, "y": 1.20864, "z": 1.20864 } }
    },
    {
      "uuid": "27168cce-5c67-4351-9a7a-adf81220e793",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 32",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -9.83697, "y": 0, "z": 15.34172 }, "rotation": { "x": 0, "y": 1, "z": 0, "w": 0.00079 }, "scale": { "x": 0.99122, "y": 0.99122, "z": 0.99122 } }
    },
    {
      "uuid": "64d1f5e9-8796-4659-9aec-ee99ae7980dc",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 33",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 12.65024, "y": 0, "z": 7.81223 }, "rotation": { "x": 0, "y": 0.28783, "z": 0, "w": -0.95768 }, "scale": { "x": 1.15045, "y": 1.15045, "z": 1.15045 } }
    },
    {
      "uuid": "58dd08de-5b3d-4bb3-a5fd-469ba3d63a4f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 34",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 17.02793, "y": 0, "z": 0.33046 }, "rotation": { "x": 0, "y": 0.87929, "z": 0, "w": -0.47629 }, "scale": { "x": 1.2499, "y": 1.2499, "z": 1.2499 } }
    },
    {
      "uuid": "9415a7da-4cad-4048-8e79-0afcbf9c0305",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 35",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -17.01233, "y": 0, "z": -0.4451 }, "rotation": { "x": 0, "y": 0.99999, "z": 0, "w": -0.00465 }, "scale": { "x": 1.04922, "y": 1.04922, "z": 1.04922 } }
    },
    {
      "uuid": "32ed7c5e-24fb-4262-9783-ba47096cbffd",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 36",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 4.21547, "y": 0, "z": 13.92555 }, "rotation": { "x": 0, "y": 0.50518, "z": 0, "w": -0.86301 }, "scale": { "x": 1.13887, "y": 1.13887, "z": 1.13887 } }
    },
    {
      "uuid": "6f2046e5-c677-45e1-886f-0bc45ba27228",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 37",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -12.46864, "y": 0, "z": 10.15947 }, "rotation": { "x": 0, "y": 0.87144, "z": 0, "w": 0.49049 }, "scale": { "x": 1.06771, "y": 1.06771, "z": 1.06771 } }
    },
    {
      "uuid": "7f4a83a6-39a4-4893-8013-e3adeefb031e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 38",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -15.39619, "y": 0, "z": 8.94004 }, "rotation": { "x": 0, "y": 0.90552, "z": 0, "w": -0.42431 }, "scale": { "x": 1.17055, "y": 1.17055, "z": 1.17055 } }
    },
    {
      "uuid": "a7cc946a-2bf3-448d-8b36-ca3eaabb2e83",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 39",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -12.57802, "y": 0, "z": 12.5202 }, "rotation": { "x": 0, "y": 0.98924, "z": 0, "w": -0.14628 }, "scale": { "x": 1.09329, "y": 1.09329, "z": 1.09329 } }
    },
    {
      "uuid": "acbe96d0-39a6-4653-8ca7-1a35cceebbe8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 40",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 13.84701, "y": 0, "z": -8.32757 }, "rotation": { "x": 0, "y": 0.37155, "z": 0, "w": 0.92841 }, "scale": { "x": 1.14163, "y": 1.14163, "z": 1.14163 } }
    },
    {
      "uuid": "a34e3348-03d6-4116-86cf-b299b1279753",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 41",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.95569, "y": 0, "z": -4.34499 }, "rotation": { "x": 0, "y": 0.69186, "z": 0, "w": -0.72203 }, "scale": { "x": 1.02162, "y": 1.02162, "z": 1.02162 } }
    },
    {
      "uuid": "f96662cb-687b-4b3b-b4da-779562140e4d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 42",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.90341, "y": 0, "z": 15.34794 }, "rotation": { "x": 0, "y": 0.56022, "z": 0, "w": -0.82834 }, "scale": { "x": 1.13331, "y": 1.13331, "z": 1.13331 } }
    },
    {
      "uuid": "4a37e877-056d-40d8-a04c-3b66033d10ed",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 43",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.718, "y": 0, "z": -1.23981 }, "rotation": { "x": 0, "y": 0.99159, "z": 0, "w": 0.1294 }, "scale": { "x": 0.88371, "y": 0.88371, "z": 0.88371 } }
    },
    {
      "uuid": "78a79265-37b7-435c-9c73-3456e3f75ca8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 44",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -16.66873, "y": 0, "z": 5.76556 }, "rotation": { "x": 0, "y": 0.63769, "z": 0, "w": -0.77029 }, "scale": { "x": 1.0875, "y": 1.0875, "z": 1.0875 } }
    },
    {
      "uuid": "ad15d472-8dc0-4471-8b50-3177c26d49d6",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 45",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -9.38584, "y": 0, "z": 13.82508 }, "rotation": { "x": 0, "y": 0.24121, "z": 0, "w": -0.97047 }, "scale": { "x": 1.24796, "y": 1.24796, "z": 1.24796 } }
    },
    {
      "uuid": "b6276a03-fd69-4f6e-8534-1701363ae09b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 46",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -9.8917, "y": 0, "z": 9.63154 }, "rotation": { "x": 0, "y": 0.50622, "z": 0, "w": -0.8624 }, "scale": { "x": 1.24757, "y": 1.24757, "z": 1.24757 } }
    },
    {
      "uuid": "e5575d14-16dd-4a4b-8329-4dfed2bf5b80",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 47",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -10.61229, "y": 0, "z": -0.99136 }, "rotation": { "x": 0, "y": 0.98036, "z": 0, "w": -0.19722 }, "scale": { "x": 0.87604, "y": 0.87604, "z": 0.87604 } }
    },
    {
      "uuid": "88287ab8-26d9-4d38-8484-7d070b92170e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 48",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 10.23862, "y": 0, "z": 13.22162 }, "rotation": { "x": 0, "y": 0.19923, "z": 0, "w": -0.97995 }, "scale": { "x": 0.85709, "y": 0.85709, "z": 0.85709 } }
    },
    {
      "uuid": "af848604-64d5-41d6-a680-4ef5f201502c",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 49",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -8.51085, "y": 0, "z": 12.46914 }, "rotation": { "x": 0, "y": 0.11781, "z": 0, "w": -0.99304 }, "scale": { "x": 1.06929, "y": 1.06929, "z": 1.06929 } }
    },
    {
      "uuid": "5a5e87d2-4515-4a64-b1a2-19da20446b47",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 50",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 13.0199, "y": 0, "z": -1.85731 }, "rotation": { "x": 0, "y": 0.02475, "z": 0, "w": 0.99969 }, "scale": { "x": 0.97854, "y": 0.97854, "z": 0.97854 } }
    },
    {
      "uuid": "6691cbee-16d7-4c53-8b57-e036256bd1b8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 51",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.15571, "y": 0, "z": 17.05561 }, "rotation": { "x": 0, "y": 0.54615, "z": 0, "w": 0.83769 }, "scale": { "x": 1.02751, "y": 1.02751, "z": 1.02751 } }
    },
    {
      "uuid": "b3bb0ed2-eb91-4821-a2d3-750013e1311a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 52",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.95076, "y": 0, "z": 11.12552 }, "rotation": { "x": 0, "y": 0.60739, "z": 0, "w": 0.7944 }, "scale": { "x": 1.16697, "y": 1.16697, "z": 1.16697 } }
    },
    {
      "uuid": "4355bbcc-94f8-4196-bfe2-831f66c7b6b6",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 53",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.65617, "y": 0, "z": -6.46416 }, "rotation": { "x": 0, "y": 0.12841, "z": 0, "w": -0.99172 }, "scale": { "x": 1.18633, "y": 1.18633, "z": 1.18633 } }
    },
    {
      "uuid": "1a993dc6-b4e6-4d67-93fd-150c486b3a30",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 54",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.60078, "y": 0, "z": 4.06285 }, "rotation": { "x": 0, "y": 0.05375, "z": 0, "w": -0.99855 }, "scale": { "x": 1.2307, "y": 1.2307, "z": 1.2307 } }
    },
    {
      "uuid": "b0138c67-2b6a-41d1-aef5-cf170554c9e4",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 55",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -17.23216, "y": 0, "z": 3.17257 }, "rotation": { "x": 0, "y": 0.07363, "z": 0, "w": -0.99729 }, "scale": { "x": 0.99437, "y": 0.99437, "z": 0.99437 } }
    },
    {
      "uuid": "8d7bc1b5-86c7-4e6a-86c6-d43d2814ce31",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 56",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -8.23576, "y": 0, "z": 15.01402 }, "rotation": { "x": 0, "y": 0.7766, "z": 0, "w": 0.62999 }, "scale": { "x": 1.18668, "y": 1.18668, "z": 1.18668 } }
    },
    {
      "uuid": "8a094a5b-6620-4923-a027-cae60f3053be",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 57",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 2.99072, "y": 0, "z": 17.04097 }, "rotation": { "x": 0, "y": 0.96897, "z": 0, "w": -0.24716 }, "scale": { "x": 1.07123, "y": 1.07123, "z": 1.07123 } }
    },
    {
      "uuid": "3dd2ab9e-72e9-4e41-899f-3ca63c8cae84",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 58",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.81633, "y": 0, "z": 6.81528 }, "rotation": { "x": 0, "y": 0.7152, "z": 0, "w": -0.69892 }, "scale": { "x": 1.02746, "y": 1.02746, "z": 1.02746 } }
    },
    {
      "uuid": "63d45894-33f7-4188-a245-4b33db4d8aa6",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 59",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 8.4226, "y": 0, "z": 10.14505 }, "rotation": { "x": 0, "y": 0.92323, "z": 0, "w": 0.38424 }, "scale": { "x": 1.24044, "y": 1.24044, "z": 1.24044 } }
    },
    {
      "uuid": "589c247c-c080-4e45-9ed6-4f8563ef5933",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 60",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -10.01627, "y": 0, "z": -12.48184 }, "rotation": { "x": 0, "y": 0.97564, "z": 0, "w": -0.21936 }, "scale": { "x": 0.95552, "y": 0.95552, "z": 0.95552 } }
    },
    {
      "uuid": "be133b76-d767-4c34-99f3-1275b2705037",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 61",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 17.03716, "y": 0, "z": -2.11606 }, "rotation": { "x": 0, "y": 0.6932, "z": 0, "w": 0.72074 }, "scale": { "x": 1.21397, "y": 1.21397, "z": 1.21397 } }
    },
    {
      "uuid": "4cdcff36-942f-4671-a1f4-403cc7e964bb",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 62",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 1.41721, "y": 0, "z": 6.59964 }, "rotation": { "x": 0, "y": 0.27277, "z": 0, "w": 0.96208 }, "scale": { "x": 0.96182, "y": 0.96182, "z": 0.96182 } }
    },
    {
      "uuid": "299e2503-73d1-4e95-b22f-7387f622a9a8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 63",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.20476, "y": 0, "z": -0.65971 }, "rotation": { "x": 0, "y": 0.09983, "z": 0, "w": 0.995 }, "scale": { "x": 1.10621, "y": 1.10621, "z": 1.10621 } }
    },
    {
      "uuid": "3849d7cb-9fc9-419f-b30f-3fbd38fcda7a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 64",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 10.33617, "y": 2.5, "z": -5.06174 }, "rotation": { "x": 0, "y": 0.98747, "z": 0, "w": 0.15778 }, "scale": { "x": 1.23531, "y": 1.23531, "z": 1.23531 } }
    },
    {
      "uuid": "d90e3dad-184b-4aa5-80bc-c866ce3d0286",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 65",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -2.907, "y": 2.5, "z": -1.52725 }, "rotation": { "x": 0, "y": 0.79486, "z": 0, "w": -0.6068 }, "scale": { "x": 1.12771, "y": 1.12771, "z": 1.12771 } }
    },
    {
      "uuid": "beab960c-d6b0-4962-ad99-411bf7eed64d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 66",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -5.67086, "y": 2.5, "z": -6.46923 }, "rotation": { "x": 0, "y": 0.96482, "z": 0, "w": -0.26292 }, "scale": { "x": 1.16297, "y": 1.16297, "z": 1.16297 } }
    },
    {
      "uuid": "45cf363f-5e0c-485c-8d0c-0b8b5bd4309e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 67",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -7.44581, "y": 2.5, "z": -7.88758 }, "rotation": { "x": 0, "y": 0.12336, "z": 0, "w": 0.99236 }, "scale": { "x": 1.057, "y": 1.057, "z": 1.057 } }
    },
    {
      "uuid": "a5dd3b7e-3f80-4a54-8df9-29ef2dfee692",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 68",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -0.85741, "y": 2.5, "z": -4.2384 }, "rotation": { "x": 0, "y": 0.70222, "z": 0, "w": 0.71196 }, "scale": { "x": 1.04347, "y": 1.04347, "z": 1.04347 } }
    },
    {
      "uuid": "4a8125c8-eb9e-48ab-9af5-4be5ab4ec51c",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 69",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -2.87056, "y": 2.5, "z": -4.09684 }, "rotation": { "x": 0, "y": 0.50694, "z": 0, "w": -0.86198 }, "scale": { "x": 0.95474, "y": 0.95474, "z": 0.95474 } }
    },
    {
      "uuid": "8b8b3225-ed30-4d33-9135-1b8b08ac7dfe",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 70",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.89991, "y": 2.5, "z": -10.69159 }, "rotation": { "x": 0, "y": 0.99072, "z": 0, "w": 0.13594 }, "scale": { "x": 1.21532, "y": 1.21532, "z": 1.21532 } }
    },
    {
      "uuid": "d36dca29-b830-4e21-85b6-8210b4267afd",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 71",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -1.51948, "y": 2.5, "z": -2.5438 }, "rotation": { "x": 0, "y": 0.92999, "z": 0, "w": 0.36759 }, "scale": { "x": 1.18982, "y": 1.18982, "z": 1.18982 } }
    },
    {
      "uuid": "1190fc22-764c-4b64-a701-ecb0b20e85fe",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 72",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -5.0987, "y": 2.5, "z": -3.12443 }, "rotation": { "x": 0, "y": 0.43011, "z": 0, "w": -0.90278 }, "scale": { "x": 0.92197, "y": 0.92197, "z": 0.92197 } }
    },
    {
      "uuid": "92ffbd33-5262-4e52-91b2-acf2fba6aff1",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 73",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.81973, "y": 2.5, "z": -4.38164 }, "rotation": { "x": 0, "y": 0.39432, "z": 0, "w": 0.91897 }, "scale": { "x": 0.88672, "y": 0.88672, "z": 0.88672 } }
    },
    {
      "uuid": "96a75b9d-3d64-46c7-a1cc-637895aeda05",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 74",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.33963, "y": 2.5, "z": -1.25272 }, "rotation": { "x": 0, "y": 0.00112, "z": 0, "w": -1 }, "scale": { "x": 1.1354, "y": 1.1354, "z": 1.1354 } }
    },
    {
      "uuid": "0a69d71d-14f2-4f95-9c68-69bcf0877d66",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 75",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.29045, "y": 2.5, "z": -8.0525 }, "rotation": { "x": 0, "y": 0.92705, "z": 0, "w": -0.37494 }, "scale": { "x": 1.23284, "y": 1.23284, "z": 1.23284 } }
    },
    {
      "uuid": "5f3eb047-fd97-4ea8-b33a-9b4e1ce9d078",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 76",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.47534, "y": 2.5, "z": -9.44351 }, "rotation": { "x": 0, "y": 0.32398, "z": 0, "w": 0.94606 }, "scale": { "x": 0.85552, "y": 0.85552, "z": 0.85552 } }
    },
    {
      "uuid": "1534e187-805e-4a1b-9aed-fbb2f2bef799",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 77",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 7.37027, "y": 2.5, "z": -2.70068 }, "rotation": { "x": 0, "y": 0.71244, "z": 0, "w": 0.70173 }, "scale": { "x": 1.1043, "y": 1.1043, "z": 1.1043 } }
    },
    {
      "uuid": "457305be-5f83-4958-bbec-28f8ac53fa17",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 78",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -4.39761, "y": 2.5, "z": -13.07356 }, "rotation": { "x": 0, "y": 0.04707, "z": 0, "w": 0.99889 }, "scale": { "x": 0.96874, "y": 0.96874, "z": 0.96874 } }
    },
    {
      "uuid": "1b9a9288-5867-4a0c-ada4-9d9a3f6ef4cc",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 79",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.22221, "y": 2.5, "z": -11.91585 }, "rotation": { "x": 0, "y": 0.97502, "z": 0, "w": 0.2221 }, "scale": { "x": 1.17026, "y": 1.17026, "z": 1.17026 } }
    },
    {
      "uuid": "e17e5a5f-a046-49cb-8c4a-68480590c8dd",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 80",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 9.30655, "y": 2.5, "z": -1.58559 }, "rotation": { "x": 0, "y": 0.55401, "z": 0, "w": 0.83251 }, "scale": { "x": 1.13829, "y": 1.13829, "z": 1.13829 } }
    },
    {
      "uuid": "f413b561-21f7-4452-b153-082c8f1af127",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 81",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -7.84683, "y": 2.5, "z": -2.95996 }, "rotation": { "x": 0, "y": 0.01191, "z": 0, "w": -0.99993 }, "scale": { "x": 1.03689, "y": 1.03689, "z": 1.03689 } }
    },
    {
      "uuid": "d36d6288-46a8-458a-a44a-3f7153b4928d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 82",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -2.067, "y": 2.5, "z": -6.35406 }, "rotation": { "x": 0, "y": 0.5536, "z": 0, "w": 0.83278 }, "scale": { "x": 1.11566, "y": 1.11566, "z": 1.11566 } }
    },
    {
      "uuid": "b0d342fa-88f1-40e8-86a9-b8d89729752b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 83",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 3.19661, "y": 2.5, "z": 3.32161 }, "rotation": { "x": 0, "y": 0.99957, "z": 0, "w": 0.02928 }, "scale": { "x": 1.23205, "y": 1.23205, "z": 1.23205 } }
    },
    {
      "uuid": "9c29477a-9598-4092-a649-de407871a855",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 84",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.83049, "y": 0, "z": -4.64548 }, "rotation": { "x": 0, "y": 0.94747, "z": 0, "w": -0.31984 }, "scale": { "x": 0.55237, "y": 0.55237, "z": 0.55237 } }
    },
    {
      "uuid": "fdc588de-1eec-4f0c-aa1d-612f743cdba5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 85",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -4.98603, "y": 0, "z": 11.77562 }, "rotation": { "x": 0, "y": 0.48135, "z": 0, "w": -0.87653 }, "scale": { "x": 0.58777, "y": 0.58777, "z": 0.58777 } }
    },
    {
      "uuid": "3c190779-8d38-4990-95fd-d7ad224d2dd3",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 86",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -6.10142, "y": 0, "z": 15.41113 }, "rotation": { "x": 0, "y": 0.99867, "z": 0, "w": -0.05163 }, "scale": { "x": 0.56494, "y": 0.56494, "z": 0.56494 } }
    },
    {
      "uuid": "549b1830-83fe-4064-934f-c40cad91664b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 87",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -12.37822, "y": 0, "z": 6.81616 }, "rotation": { "x": 0, "y": 0.1821, "z": 0, "w": 0.98328 }, "scale": { "x": 0.45153, "y": 0.45153, "z": 0.45153 } }
    },
    {
      "uuid": "a39ce7f0-5dfa-4337-8c79-6281533a2679",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 88",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -14.95331, "y": 0, "z": -6.80926 }, "rotation": { "x": 0, "y": 0.00485, "z": 0, "w": 0.99999 }, "scale": { "x": 0.43524, "y": 0.43524, "z": 0.43524 } }
    },
    {
      "uuid": "62ebc33a-3dc6-4cf3-855b-dd38fcca6fcf",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 89",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -10.23266, "y": 0, "z": 12.57829 }, "rotation": { "x": 0, "y": 0.65192, "z": 0, "w": 0.75829 }, "scale": { "x": 0.4661, "y": 0.4661, "z": 0.4661 } }
    },
    {
      "uuid": "48d62b85-4e56-4400-ae4e-1528179e1302",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 90",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 10.21276, "y": 0, "z": 7.90694 }, "rotation": { "x": 0, "y": 0.96821, "z": 0, "w": -0.25016 }, "scale": { "x": 0.55884, "y": 0.55884, "z": 0.55884 } }
    },
    {
      "uuid": "e91b396a-7f0c-4ec5-b587-c4f577e567b5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 91",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -2.59779, "y": 0, "z": 18.45761 }, "rotation": { "x": 0, "y": 0.62629, "z": 0, "w": 0.77959 }, "scale": { "x": 0.45286, "y": 0.45286, "z": 0.45286 } }
    },
    {
      "uuid": "f0396cda-39e9-4d15-a037-97c19d089423",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 92",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.34276, "y": 0, "z": 9.64851 }, "rotation": { "x": 0, "y": 0.28207, "z": 0, "w": 0.95939 }, "scale": { "x": 0.53345, "y": 0.53345, "z": 0.53345 } }
    },
    {
      "uuid": "d68fd852-ab28-425a-9edc-c5f792cb092e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 93",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -4.08426, "y": 0, "z": 13.0427 }, "rotation": { "x": 0, "y": 0.59166, "z": 0, "w": -0.80618 }, "scale": { "x": 0.43257, "y": 0.43257, "z": 0.43257 } }
    },
    {
      "uuid": "b2e186db-fa9e-4817-be5b-6a0f2bacaaeb",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 94",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -12.01614, "y": 0, "z": 2.04274 }, "rotation": { "x": 0, "y": 0.94425, "z": 0, "w": 0.32923 }, "scale": { "x": 0.47076, "y": 0.47076, "z": 0.47076 } }
    },
    {
      "uuid": "d17cc72b-c2dc-4f62-a224-a70803aae597",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 95",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 8.77857, "y": 0, "z": 12.38922 }, "rotation": { "x": 0, "y": 0.13771, "z": 0, "w": -0.99047 }, "scale": { "x": 0.51664, "y": 0.51664, "z": 0.51664 } }
    },
    {
      "uuid": "61fa9d82-431d-4d49-b8c1-d1d72c0b8ae8",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 96",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.61665, "y": 0, "z": -1.72014 }, "rotation": { "x": 0, "y": 0.30783, "z": 0, "w": 0.95144 }, "scale": { "x": 0.49549, "y": 0.49549, "z": 0.49549 } }
    },
    {
      "uuid": "76d3a393-ef57-4400-b173-1fe73a37b8c9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 97",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.77231, "y": 0, "z": -6.08384 }, "rotation": { "x": 0, "y": 0.85744, "z": 0, "w": 0.51458 }, "scale": { "x": 0.54979, "y": 0.54979, "z": 0.54979 } }
    },
    {
      "uuid": "21fe4f2e-a886-4be6-a9d0-eeae315aa674",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 98",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.87838, "y": 0, "z": -8.72547 }, "rotation": { "x": 0, "y": 0.8145, "z": 0, "w": 0.58016 }, "scale": { "x": 0.56011, "y": 0.56011, "z": 0.56011 } }
    },
    {
      "uuid": "0d9ec281-6e64-4d86-9cfb-b505946f99e5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 99",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -17.01842, "y": 0, "z": -1.90681 }, "rotation": { "x": 0, "y": 0.99116, "z": 0, "w": -0.13268 }, "scale": { "x": 0.5275, "y": 0.5275, "z": 0.5275 } }
    },
    {
      "uuid": "e1160c9f-3481-459a-9c29-3f64d5586de1",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 100",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -5.55498, "y": 0, "z": 6.45515 }, "rotation": { "x": 0, "y": 0.83207, "z": 0, "w": 0.55467 }, "scale": { "x": 0.56472, "y": 0.56472, "z": 0.56472 } }
    },
    {
      "uuid": "da940673-ccbf-49e0-9a6c-61440aaf1b6d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 101",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -15.62541, "y": 0, "z": 4.4514 }, "rotation": { "x": 0, "y": 0.05273, "z": 0, "w": -0.99861 }, "scale": { "x": 0.43345, "y": 0.43345, "z": 0.43345 } }
    },
    {
      "uuid": "0e96c3c3-90b5-4428-b073-404e46ab1270",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 102",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 16.19513, "y": 0, "z": 1.08987 }, "rotation": { "x": 0, "y": 0.50904, "z": 0, "w": 0.86075 }, "scale": { "x": 0.56582, "y": 0.56582, "z": 0.56582 } }
    },
    {
      "uuid": "c2e60f04-32b5-4c9d-980a-ec30d064a307",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 103",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 15.27446, "y": 0, "z": -7.70627 }, "rotation": { "x": 0, "y": 0.24191, "z": 0, "w": -0.9703 }, "scale": { "x": 0.59317, "y": 0.59317, "z": 0.59317 } }
    },
    {
      "uuid": "b6a14747-ba5a-446e-b63e-486fc5380a7f",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 104",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.98452, "y": 0, "z": 9.87789 }, "rotation": { "x": 0, "y": 0.93484, "z": 0, "w": 0.35508 }, "scale": { "x": 0.44504, "y": 0.44504, "z": 0.44504 } }
    },
    {
      "uuid": "dde6f6e2-cfc7-4ede-ad3b-b07eac65b74a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 105",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 3.88524, "y": 0, "z": 16.44735 }, "rotation": { "x": 0, "y": 0.82952, "z": 0, "w": 0.55847 }, "scale": { "x": 0.52953, "y": 0.52953, "z": 0.52953 } }
    },
    {
      "uuid": "54ddb70c-2090-44af-86b9-010414e9fddf",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 106",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.83994, "y": 0, "z": -7.84887 }, "rotation": { "x": 0, "y": 0.89701, "z": 0, "w": 0.442 }, "scale": { "x": 0.4706, "y": 0.4706, "z": 0.4706 } }
    },
    {
      "uuid": "50faa169-d07a-4bcb-91f9-68abec82c058",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 107",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.36868, "y": 0, "z": 13.15566 }, "rotation": { "x": 0, "y": 0.12509, "z": 0, "w": -0.99215 }, "scale": { "x": 0.54041, "y": 0.54041, "z": 0.54041 } }
    },
    {
      "uuid": "f8d56220-e628-4d24-95ed-d28f64355d3b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 108",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.23322, "y": 0, "z": -11.98125 }, "rotation": { "x": 0, "y": 0.31431, "z": 0, "w": 0.94932 }, "scale": { "x": 0.54705, "y": 0.54705, "z": 0.54705 } }
    },
    {
      "uuid": "d8948781-4c7f-42f4-881d-929cc205e298",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 109",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -11.86456, "y": 0, "z": 11.5215 }, "rotation": { "x": 0, "y": 0.94794, "z": 0, "w": 0.31846 }, "scale": { "x": 0.52691, "y": 0.52691, "z": 0.52691 } }
    },
    {
      "uuid": "1741d464-9009-4c7a-ba24-13e2dca39729",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 110",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.04449, "y": 0, "z": 8.3325 }, "rotation": { "x": 0, "y": 0.87871, "z": 0, "w": 0.47736 }, "scale": { "x": 0.43229, "y": 0.43229, "z": 0.43229 } }
    },
    {
      "uuid": "ea31869b-1ac9-4c62-a57b-449072f79913",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 111",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 11.51809, "y": 0, "z": 12.41306 }, "rotation": { "x": 0, "y": 0.40071, "z": 0, "w": 0.9162 }, "scale": { "x": 0.43293, "y": 0.43293, "z": 0.43293 } }
    },
    {
      "uuid": "e362d3e4-4990-48c4-bafd-37f104c08067",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 112",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -13.68627, "y": 0, "z": 7.11388 }, "rotation": { "x": 0, "y": 0.32161, "z": 0, "w": 0.94687 }, "scale": { "x": 0.55935, "y": 0.55935, "z": 0.55935 } }
    },
    {
      "uuid": "e1a1fc76-b90e-45a9-9b33-8bc44fe030aa",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 113",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 14.49633, "y": 0, "z": 9.82301 }, "rotation": { "x": 0, "y": 0.98753, "z": 0, "w": 0.15745 }, "scale": { "x": 0.494, "y": 0.494, "z": 0.494 } }
    },
    {
      "uuid": "42f75513-dc1f-42af-8e5b-f00567325548",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 114",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -17.13771, "y": 0, "z": 4.31954 }, "rotation": { "x": 0, "y": 0.8564, "z": 0, "w": -0.51631 }, "scale": { "x": 0.58976, "y": 0.58976, "z": 0.58976 } }
    },
    {
      "uuid": "ae1b799f-efd6-4f63-9e11-71c4c3f5ca26",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 115",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 6.09839, "y": 0, "z": 11.53474 }, "rotation": { "x": 0, "y": 0.94569, "z": 0, "w": 0.32507 }, "scale": { "x": 0.51822, "y": 0.51822, "z": 0.51822 } }
    },
    {
      "uuid": "c920dcb1-275d-4c42-bae8-095595d7a7c9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 116",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -15.49221, "y": 0, "z": 1.97096 }, "rotation": { "x": 0, "y": 0.85687, "z": 0, "w": 0.51552 }, "scale": { "x": 0.42778, "y": 0.42778, "z": 0.42778 } }
    },
    {
      "uuid": "95106c16-4552-4912-a26f-cd79c0e7ac6b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 117",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 16.46506, "y": 0, "z": 5.41219 }, "rotation": { "x": 0, "y": 0.72005, "z": 0, "w": -0.69392 }, "scale": { "x": 0.4953, "y": 0.4953, "z": 0.4953 } }
    },
    {
      "uuid": "92d0703d-9e0d-4f08-b6cb-af3ee0136f6a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 118",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 11.58011, "y": 0, "z": 7.22657 }, "rotation": { "x": 0, "y": 0.99026, "z": 0, "w": -0.1392 }, "scale": { "x": 0.57221, "y": 0.57221, "z": 0.57221 } }
    },
    {
      "uuid": "68fb4402-ce7b-4e34-8d98-529dd3081b9b",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 119",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 4.74438, "y": 0, "z": 15.39427 }, "rotation": { "x": 0, "y": 0.98312, "z": 0, "w": 0.18296 }, "scale": { "x": 0.57235, "y": 0.57235, "z": 0.57235 } }
    },
    {
      "uuid": "c5ea98f4-fad2-4c05-b079-aa9a65cff5ea",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 120",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -16.4357, "y": 0, "z": 7.52732 }, "rotation": { "x": 0, "y": 0.79991, "z": 0, "w": -0.60013 }, "scale": { "x": 0.48291, "y": 0.48291, "z": 0.48291 } }
    },
    {
      "uuid": "ddfa641d-a9f3-4d52-95e7-7d39dd197463",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 121",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 5.31601, "y": 0, "z": 13.30695 }, "rotation": { "x": 0, "y": 0.88282, "z": 0, "w": -0.46972 }, "scale": { "x": 0.57985, "y": 0.57985, "z": 0.57985 } }
    },
    {
      "uuid": "a0234c1b-c3c6-4f47-8a82-3ca10ecee6dc",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 122",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 0.13356, "y": 0, "z": 17.84013 }, "rotation": { "x": 0, "y": 0.85471, "z": 0, "w": -0.5191 }, "scale": { "x": 0.51111, "y": 0.51111, "z": 0.51111 } }
    },
    {
      "uuid": "39875bb0-af7f-4872-bbbb-0935142fe56a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 123",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 3.60487, "y": 0, "z": 18.08557 }, "rotation": { "x": 0, "y": 0.7267, "z": 0, "w": -0.68695 }, "scale": { "x": 0.46985, "y": 0.46985, "z": 0.46985 } }
    },
    {
      "uuid": "097122c0-d274-4317-ac24-a4729a562407",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 124",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -5.36068, "y": 2.5, "z": -8.80552 }, "rotation": { "x": 0, "y": 0.99042, "z": 0, "w": -0.13811 }, "scale": { "x": 0.48668, "y": 0.48668, "z": 0.48668 } }
    },
    {
      "uuid": "e645d6df-7d49-4891-a101-21b78cb48202",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 125",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.67852, "y": 2.5, "z": -0.01048 }, "rotation": { "x": 0, "y": 0.99996, "z": 0, "w": 0.00918 }, "scale": { "x": 0.52709, "y": 0.52709, "z": 0.52709 } }
    },
    {
      "uuid": "00f1a4b0-55a2-447e-8865-9c80d4a90c9d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 126",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.90677, "y": 2.5, "z": -11.81864 }, "rotation": { "x": 0, "y": 0.7494, "z": 0, "w": -0.66212 }, "scale": { "x": 0.54097, "y": 0.54097, "z": 0.54097 } }
    },
    {
      "uuid": "dcd04da0-ac9a-47d1-ae6f-0e2161da1844",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 127",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 9.20915, "y": 2.5, "z": -3.28373 }, "rotation": { "x": 0, "y": 0.1793, "z": 0, "w": -0.9838 }, "scale": { "x": 0.55176, "y": 0.55176, "z": 0.55176 } }
    },
    {
      "uuid": "5aa571a2-03a4-4441-ab9c-778f5f3bf2fe",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 128",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -3.21772, "y": 2.5, "z": -5.08639 }, "rotation": { "x": 0, "y": 0.86762, "z": 0, "w": -0.49723 }, "scale": { "x": 0.52714, "y": 0.52714, "z": 0.52714 } }
    },
    {
      "uuid": "5da685e4-e842-4da0-92ac-f51d3c1a00a2",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 129",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 3.39977, "y": 2.5, "z": 1.71125 }, "rotation": { "x": 0, "y": 0.97905, "z": 0, "w": -0.20362 }, "scale": { "x": 0.44852, "y": 0.44852, "z": 0.44852 } }
    },
    {
      "uuid": "7f90d7c8-ed17-46c7-ae50-f507a43b2bd9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 130",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 0.6624, "y": 2.5, "z": -3.85967 }, "rotation": { "x": 0, "y": 0.31975, "z": 0, "w": 0.9475 }, "scale": { "x": 0.60459, "y": 0.60459, "z": 0.60459 } }
    },
    {
      "uuid": "10a932e7-2c5d-4713-96c9-d6ce53d07387",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 131",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -8.06046, "y": 2.5, "z": -5.51823 }, "rotation": { "x": 0, "y": 0.80256, "z": 0, "w": 0.59658 }, "scale": { "x": 0.49108, "y": 0.49108, "z": 0.49108 } }
    },
    {
      "uuid": "ca378288-817d-4101-abe7-34d4403c975a",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 132",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 31.6785, "y": 0.15, "z": 2.7004 }, "rotation": { "x": 0, "y": 0.35048, "z": 0, "w": -0.93657 }, "scale": { "x": 0.91563, "y": 0.91563, "z": 0.91563 } }
    },
    {
      "uuid": "17412da2-508f-4bb4-b579-a44e6a7ce9b2",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 133",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 30.26693, "y": 0.15, "z": 1.25768 }, "rotation": { "x": 0, "y": 0.43991, "z": 0, "w": 0.89804 }, "scale": { "x": 0.87295, "y": 0.87295, "z": 0.87295 } }
    },
    {
      "uuid": "8a1f6454-e129-45bf-b509-7262163b5901",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 134",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 30.99718, "y": 0.15, "z": 4.30096 }, "rotation": { "x": 0, "y": 0.44256, "z": 0, "w": -0.89674 }, "scale": { "x": 1.1892, "y": 1.1892, "z": 1.1892 } }
    },
    {
      "uuid": "71e44b05-c8d0-4b59-b9cb-247fa2babf44",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 135",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 33.38594, "y": 0.15, "z": 4.14863 }, "rotation": { "x": 0, "y": 0.00813, "z": 0, "w": 0.99997 }, "scale": { "x": 0.96008, "y": 0.96008, "z": 0.96008 } }
    },
    {
      "uuid": "929f56fc-3d19-42d0-a845-00ba5310deb9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 136",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 33.09458, "y": 0.15, "z": 2.18222 }, "rotation": { "x": 0, "y": 0.45622, "z": 0, "w": -0.88987 }, "scale": { "x": 0.98649, "y": 0.98649, "z": 0.98649 } }
    },
    {
      "uuid": "724ed687-e4f4-4bbd-9a06-fcf9c436b268",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 137",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 29.12888, "y": 1.6, "z": -16.60726 }, "rotation": { "x": 0, "y": 0.347, "z": 0, "w": 0.93786 }, "scale": { "x": 1.2432, "y": 1.2432, "z": 1.2432 } }
    },
    {
      "uuid": "1fc0a127-0c69-4aaf-a4c9-63ab83d84944",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 138",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 32.69686, "y": 1.6, "z": -15.70545 }, "rotation": { "x": 0, "y": 0.72343, "z": 0, "w": 0.6904 }, "scale": { "x": 1.18238, "y": 1.18238, "z": 1.18238 } }
    },
    {
      "uuid": "9bc73e1a-9f0a-4b66-9f89-8a951e7a5259",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 139",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 31.07327, "y": 1.6, "z": -17.85138 }, "rotation": { "x": 0, "y": 0.91505, "z": 0, "w": -0.40335 }, "scale": { "x": 0.95245, "y": 0.95245, "z": 0.95245 } }
    },
    {
      "uuid": "27348462-adbe-44b8-9c82-1d5f25e40211",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 140",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 32.67591, "y": 1.6, "z": -14.07329 }, "rotation": { "x": 0, "y": 0.94002, "z": 0, "w": -0.34111 }, "scale": { "x": 0.91498, "y": 0.91498, "z": 0.91498 } }
    },
    {
      "uuid": "18a1d66c-11a1-4dc9-8f68-f66d5a325f2e",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 141",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 29.15517, "y": 1.6, "z": -15.04719 }, "rotation": { "x": 0, "y": 0.87159, "z": 0, "w": 0.49023 }, "scale": { "x": 1.16738, "y": 1.16738, "z": 1.16738 } }
    },
    {
      "uuid": "c7f703c5-51fc-4473-8ef1-e4da3d1b98a3",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 142",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -19.65147, "y": 8.4, "z": -11.64556 }, "rotation": { "x": 0, "y": 0.62194, "z": 0, "w": 0.78307 }, "scale": { "x": 1.11823, "y": 1.11823, "z": 1.11823 } }
    },
    {
      "uuid": "0473c114-78cb-4d22-a80a-672a78584ef7",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 143",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -22.71268, "y": 8.4, "z": -13.13218 }, "rotation": { "x": 0, "y": 0.96995, "z": 0, "w": -0.24329 }, "scale": { "x": 0.85446, "y": 0.85446, "z": 0.85446 } }
    },
    {
      "uuid": "e6fb026e-286a-4401-8a09-2181d0e4f1d5",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 144",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -19.88753, "y": 8.4, "z": -13.28533 }, "rotation": { "x": 0, "y": 0.99868, "z": 0, "w": 0.0513 }, "scale": { "x": 0.92956, "y": 0.92956, "z": 0.92956 } }
    },
    {
      "uuid": "a2c4997d-ac7c-485b-9edf-8563162a28f3",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 145",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -21.49043, "y": 8.4, "z": -11.70985 }, "rotation": { "x": 0, "y": 0.59862, "z": 0, "w": 0.80103 }, "scale": { "x": 1.1738, "y": 1.1738, "z": 1.1738 } }
    },
    {
      "uuid": "de9e2dd4-d01c-4a76-9342-f89bc50b2122",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 146",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -22.84427, "y": 8.4, "z": -15.37978 }, "rotation": { "x": 0, "y": 0.94763, "z": 0, "w": -0.31938 }, "scale": { "x": 0.91694, "y": 0.91694, "z": 0.91694 } }
    },
    {
      "uuid": "9e40c7f7-85c0-4914-b5e2-a015d7fb96d6",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 147",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -0.63248, "y": 5, "z": -12.56294 }, "rotation": { "x": 0, "y": 0.83993, "z": 0, "w": 0.5427 }, "scale": { "x": 0.4119, "y": 0.4119, "z": 0.4119 } }
    },
    {
      "uuid": "60bec3d0-93b8-400d-a38a-dbb7a63936e9",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 148",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 8.60756, "y": 5, "z": -9.01515 }, "rotation": { "x": 0, "y": 0.96898, "z": 0, "w": -0.24712 }, "scale": { "x": 0.4445, "y": 0.4445, "z": 0.4445 } }
    },
    {
      "uuid": "9a54c9c6-3d88-4bd3-960a-11f88b45087d",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 149",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 0.73413, "y": 5, "z": -8.15292 }, "rotation": { "x": 0, "y": 0.00126, "z": 0, "w": -1 }, "scale": { "x": 0.40693, "y": 0.40693, "z": 0.40693 } }
    },
    {
      "uuid": "929a0ab9-907a-4432-a278-57abe9161be0",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 150",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 9.04834, "y": 5, "z": -11.05844 }, "rotation": { "x": 0, "y": 0.98511, "z": 0, "w": -0.17193 }, "scale": { "x": 0.41936, "y": 0.41936, "z": 0.41936 } }
    },
    {
      "uuid": "76661c2d-2824-4ef3-b0e6-ebfb2b85effb",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 151",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": 7.93242, "y": 5, "z": -14.19159 }, "rotation": { "x": 0, "y": 0.88976, "z": 0, "w": -0.45642 }, "scale": { "x": 0.45432, "y": 0.45432, "z": 0.45432 } }
    },
    {
      "uuid": "ea29be27-5b1f-497e-a17e-4ee954e2e0de",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 152",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -0.64946, "y": 5, "z": -9.13803 }, "rotation": { "x": 0, "y": 0.99603, "z": 0, "w": -0.089 }, "scale": { "x": 0.50081, "y": 0.50081, "z": 0.50081 } }
    },
    {
      "uuid": "152e7bbf-0963-4164-a107-0e262663f05c",
      "parent": "307dd8e2-ab92-4c00-afbf-c265744ec1bc",
      "name": "Grass 153",
      "instance": "{{Asset:scenes/grass.json}}",
      "Transform3D": { "position": { "x": -0.90536, "y": 5, "z": -10.33145 }, "rotation": { "x": 0, "y": 0.79452, "z": 0, "w": -0.60724 }, "scale": { "x": 0.38314, "y": 0.38314, "z": 0.38314 } }
    },
    {
      "uuid": "c2508d62-c7c7-40c6-9508-887cf4bb5050",
      "name": "Fade",
      "CanvasLayer": { "layer": 5 }
    },
    {
      "uuid": "fa511482-fa47-4c96-bae9-c0eb88d8c5f1",
      "parent": "c2508d62-c7c7-40c6-9508-887cf4bb5050",
      "name": "Dark",
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore" },
      "ColorRect": { "color": { "r": 0.02, "g": 0.03, "b": 0.05, "a": 0 } },
      "scripts": [ { "type": "{{Namespace}}.Fade" } ]
    },
    {
      "uuid": "39133b0d-ad91-4635-8e7c-33c78afb2d25",
      "name": "Interface",
      "CanvasLayer": { "layer": 1 },
      "Control": { "position": "anchored", "anchor_right": 1, "anchor_bottom": 1, "mouse_filter": "ignore", "theme": "{{Asset:Assets/Theme.json}}" }
    },
    {
      "uuid": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b",
      "parent": "39133b0d-ad91-4635-8e7c-33c78afb2d25",
      "name": "Lights found",
      "Control": { "position": "anchored", "anchor_left": 0.5, "anchor_right": 0.5, "offset_top": 18, "grow_horizontal": "both", "mouse_filter": "ignore" },
      "BoxContainer": { "alignment_x": "center", "separation": 8 },
      "scripts": [
        { "type": "{{Namespace}}.LightCount", "Number": "a6c43540-cb2b-402e-8ef5-fc427c1277e0", "Pill": "ed10cf4d-ad11-4445-9f1b-f7eb6b566ba4" },
        { "type": "{{Namespace}}.Hints", "Text": "77f2b589-c644-4df4-9505-3b13a0d180eb", "Pill": "6879b1bd-1f2a-437b-ae70-776b437c380a" }
      ]
    },
    {
      "uuid": "ed10cf4d-ad11-4445-9f1b-f7eb6b566ba4",
      "parent": "76ffd8bd-291c-4840-8acd-2be43ce7ff8b",
      "name": "Pill",
      "Control": { "type_variation": "Pill" },
      "PanelContainer": {}
    },
    {
      "uuid": "a377e786-6b1f-48eb-9d52-d2131c438ebf",
      "parent": "ed10cf4d-ad11-4445-9f1b-f7eb6b566ba4",
      "name": "Row",
      "Control": {},
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center", "separation": 10 }
    },
    {
      "uuid": "5bb4fc96-6a85-43f9-8b52-17a4fbea7c67",
      "parent": "a377e786-6b1f-48eb-9d52-d2131c438ebf",
      "name": "Icon",
      "Control": { "width": { "mode": "fixed", "value": 30 }, "height": { "mode": "fixed", "value": 30 } },
      "TextureRect": { "stretch": "contain", "texture": "{{Asset:Assets/Light.png}}" }
    },
    {
      "uuid": "a6c43540-cb2b-402e-8ef5-fc427c1277e0",
      "parent": "a377e786-6b1f-48eb-9d52-d2131c438ebf",
      "name": "Number",
      "Control": { "type_variation": "Number" },
      "Label": { "text": "0 / 8", "wrap": "none" }
    },
    {
      "uuid": "6879b1bd-1f2a-437b-ae70-776b437c380a",
      "parent": "39133b0d-ad91-4635-8e7c-33c78afb2d25",
      "name": "Hint",
      "Control": { "position": "anchored", "anchor_left": 0.5, "anchor_right": 0.5, "anchor_top": 1, "anchor_bottom": 1, "offset_top": -34, "offset_bottom": -34, "grow_horizontal": "both", "grow_vertical": "begin", "mouse_filter": "ignore", "type_variation": "HintPill" },
      "PanelContainer": {}
    },
    {
      "uuid": "77f2b589-c644-4df4-9505-3b13a0d180eb",
      "parent": "6879b1bd-1f2a-437b-ae70-776b437c380a",
      "name": "Text",
      "Control": { "type_variation": "Hint" },
      "Label": { "text": "W A S D: run     Mouse: look round     Space: jump", "horizontal_alignment": "center" }
    },
    {
      "uuid": "b15fe5bb-b7b1-4c87-9a47-1e145a142e12",
      "parent": "39133b0d-ad91-4635-8e7c-33c78afb2d25",
      "name": "Card",
      "Control": { "type_variation": "Card", "position": "anchored", "anchor_left": 1, "anchor_right": 1, "anchor_top": 0.5, "anchor_bottom": 0.5, "offset_left": -56, "offset_right": -56, "grow_horizontal": "begin", "grow_vertical": "both" },
      "Popup": { "centered": false, "close_on_click_outside": false, "veil": { "r": 0.02, "g": 0.04, "b": 0.07, "a": 0.12 } },
      "PanelContainer": {}
    },
    {
      "uuid": "9b6acb32-2c0d-44ec-93fa-da31b11d5b79",
      "parent": "b15fe5bb-b7b1-4c87-9a47-1e145a142e12",
      "name": "Column",
      "Control": { "width": { "mode": "fixed", "value": 400 } },
      "BoxContainer": { "alignment_x": "center", "separation": 14 }
    },
    {
      "uuid": "482ff09f-226f-49a7-a385-8d753226a96f",
      "parent": "9b6acb32-2c0d-44ec-93fa-da31b11d5b79",
      "name": "Icon",
      "Control": { "width": { "mode": "fixed", "value": 72 }, "height": { "mode": "fixed", "value": 72 } },
      "TextureRect": { "stretch": "contain", "texture": "{{Asset:Assets/Light.png}}" }
    },
    {
      "uuid": "5b5f15d9-536d-4d84-8239-ee9ecccf4281",
      "parent": "9b6acb32-2c0d-44ec-93fa-da31b11d5b79",
      "name": "Title",
      "Control": { "type_variation": "Heading" },
      "Label": { "text": "The tower shines", "horizontal_alignment": "center" }
    },
    {
      "uuid": "4bf8ed4d-b2b2-421a-bab5-5dd2e758685e",
      "parent": "9b6acb32-2c0d-44ec-93fa-da31b11d5b79",
      "name": "Time",
      "Control": { "type_variation": "Body" },
      "Label": { "text": "It took you 0:00.", "horizontal_alignment": "center" }
    },
    {
      "uuid": "fae0e19c-26ca-4de3-a1eb-228ba704d68c",
      "parent": "9b6acb32-2c0d-44ec-93fa-da31b11d5b79",
      "name": "Buttons",
      "Control": {},
      "BoxContainer": { "direction": "horizontal", "alignment_x": "center", "separation": 12 }
    },
    {
      "uuid": "984964cb-5672-423c-9ba7-c805478abe9c",
      "parent": "fae0e19c-26ca-4de3-a1eb-228ba704d68c",
      "name": "Play again",
      "Control": { "type_variation": "Primary" },
      "Button": { "text": "Play again" },
      "Focus": { "right": "33881744-ea04-46f8-aef2-606cde9b5239" },
      "connections": [ { "on": "Button.Pressed", "to": "fbae00c8-919b-464e-8e82-b92c8189ae2d", "call": "{{Namespace}}.Journey.BeginAgain" } ]
    },
    {
      "uuid": "33881744-ea04-46f8-aef2-606cde9b5239",
      "parent": "fae0e19c-26ca-4de3-a1eb-228ba704d68c",
      "name": "Stay",
      "Control": {},
      "Button": { "text": "Stay a while" },
      "Focus": { "left": "984964cb-5672-423c-9ba7-c805478abe9c" },
      "connections": [ { "on": "Button.Pressed", "to": "fbae00c8-919b-464e-8e82-b92c8189ae2d", "call": "{{Namespace}}.Journey.Stay" } ]
    }
  ]
}
