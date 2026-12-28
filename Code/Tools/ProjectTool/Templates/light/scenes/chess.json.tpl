{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Game of chess",
      "Transform3D": {},
      "scripts": [ { "type": "{{Namespace}}.Stand", "Title": "Near and far", "About": "A lens is sharp at one distance only. All else is blurred into the shape of its aperture, and small lights become discs", "Source": "scenes/chess.json: Depth Of Field 3D, and the Aperture of the camera in scenes/main.json", "Distance": 1.55, "Middle": 0.93 }, { "type": "{{Namespace}}.Comparison", "LookWith": "694c1ea0-07e8-4ac5-8939-b21228efbbdb", "LookWithout": "333732cb-264b-4614-9723-42b09ffdbd50", "SaidWith": "Wide open, f/1.4", "SaidWithout": "Stopped down: sharp all the way" }, { "type": "{{Namespace}}.PullsFocus", "Near": "fa6fed76-31a5-4466-b35b-aa5982baa036", "Far": "13fe64f2-0d66-4442-a0a8-db1ba585c75d" } ]
    },
    {
      "uuid": "1d73f9c4-ae71-463c-9487-22b2928c99dc",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Room",
      "instance": "{{Asset:scenes/room.json}}",
      "Transform3D": {},
      "changes": [
        { "uuid": "45259f5c-68c8-5ab9-bb09-ba98093ff787", "path": "Floor", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Dark boards.mat3d}}" } },
        { "uuid": "87472775-dcd4-51e8-8541-74d9f0c25da4", "path": "Back", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Petrol.mat3d}}" } },
        { "uuid": "3a0a8db6-6f57-5874-a34b-100af037e8d6", "path": "Left", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Petrol.mat3d}}" } },
        { "uuid": "6187191d-9fc6-529e-bcf1-e430008b82d0", "path": "Right", "Material3D": { "material": "{{Asset:Assets/Materials/Walls/Petrol.mat3d}}" } }
      ]
    },
    {
      "uuid": "37217e59-c770-42d7-9ab6-6ce6e167ed52",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Table",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Table.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" },
      "Transform3D": { "position": { "x": 0, "y": 0, "z": 0.35 } }
    },
    {
      "uuid": "f60583dd-9dff-46af-b7f1-31c3bc9fd5a2",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Board",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Chessboard.glb}}#mesh/0" },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Frame", "material": "{{Asset:Assets/Materials/Stuff/Walnut.mat3d}}" }, { "surface": "Dark field", "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" }, { "surface": "Light field", "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 0.765, "z": 0.35 } }
    },
    {
      "uuid": "fa6fed76-31a5-4466-b35b-aa5982baa036",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light king",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/King.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": -0.135, "y": 0.79, "z": 0.665 } }
    },
    {
      "uuid": "cc0495ea-cce7-4edf-9fbb-9e8bf3848b31",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light rook",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rook.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": -0.315, "y": 0.79, "z": 0.665 } }
    },
    {
      "uuid": "0de81383-c103-4d58-8e55-dcb8d6663fad",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light bishop",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bishop.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": 0.135, "y": 0.79, "z": 0.575 } }
    },
    {
      "uuid": "01d84cbd-a355-45e3-988e-6a86121076fb",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": -0.225, "y": 0.79, "z": 0.575 } }
    },
    {
      "uuid": "03c307c3-0d9f-40cc-ab26-99c10d4e14c1",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": 0.225, "y": 0.79, "z": 0.575 } }
    },
    {
      "uuid": "3f3b4bc5-8cca-403b-aa4f-bd9e14873462",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": 0.045, "y": 0.79, "z": 0.395 } }
    },
    {
      "uuid": "4a8c1b60-7448-451f-a082-63d2b605d789",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Boxwood.mat3d}}" },
      "Transform3D": { "position": { "x": -0.135, "y": 0.79, "z": 0.485 } }
    },
    {
      "uuid": "13fe64f2-0d66-4442-a0a8-db1ba585c75d",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark queen",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Queen.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": 0.045, "y": 0.79, "z": 0.125 } }
    },
    {
      "uuid": "b0dbaab3-5ce0-4b57-b2b1-8b366ee515fe",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark king",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/King.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": 0.225, "y": 0.79, "z": 0.035 } }
    },
    {
      "uuid": "c487f8ab-451a-4cc7-8727-1e4c9993de61",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark rook",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Rook.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": -0.225, "y": 0.79, "z": 0.035 } }
    },
    {
      "uuid": "2d45825d-216b-4473-a1bf-cc461ead8153",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark bishop",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Bishop.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": -0.135, "y": 0.79, "z": 0.215 } }
    },
    {
      "uuid": "d9039a31-403a-42e7-afd4-1df8213d052c",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": -0.045, "y": 0.79, "z": 0.305 } }
    },
    {
      "uuid": "09ee594b-6aad-4f93-9181-08a7592a1d14",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": 0.135, "y": 0.79, "z": 0.215 } }
    },
    {
      "uuid": "870b7d51-da6f-4c8f-92d3-9df31e9f1f83",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": 0.315, "y": 0.79, "z": 0.125 } }
    },
    {
      "uuid": "3b0c2bd4-1a37-4d7c-b8b6-dc107f144bb2",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Dark pawn",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/Pawn.glb}}#mesh/0" },
      "Material3D": { "material": "{{Asset:Assets/Materials/Stuff/Ebony.mat3d}}" },
      "Transform3D": { "position": { "x": -0.315, "y": 0.79, "z": 0.125 } }
    },
    {
      "uuid": "5de2c6a8-08a2-4381-84f0-417387202c86",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "String of lights",
      "MeshInstance3D": { "mesh": "{{Asset:Assets/Forms/String of lights.glb}}#mesh/0", "cast_shadow": false },
      "SurfaceMaterials3D": { "surfaces": [ { "surface": "Wire", "material": "{{Asset:Assets/Materials/Stuff/Iron.mat3d}}" }, { "surface": "Bulbs", "material": "{{Asset:Assets/Materials/Glow/Bulbs.mat3d}}" } ] },
      "Transform3D": { "position": { "x": 0, "y": 1.25, "z": -1.35 } }
    },
    {
      "uuid": "0ddd3391-07fa-4879-b5fc-da0757d05a22",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Lamp over the table",
      "SpotLight3D": { "color": { "r": 1, "g": 0.682, "b": 0.403, "a": 1 }, "intensity": 1500, "range": 5, "radius": 0.06, "angle": 0.75, "blend": 0.6 },
      "Shadow3D": {},
      "Transform3D": { "position": { "x": 0.75, "y": 2.5, "z": 0.75 }, "rotation": { "x": -0.45322, "y": 0.4206, "z": 0.25661, "w": 0.74286 } }
    },
    {
      "uuid": "2cb619c9-3810-4a66-bd17-df9c628e2134",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Light of the string",
      "PointLight3D": { "color": { "r": 1, "g": 0.624, "b": 0.275, "a": 1 }, "intensity": 260, "range": 3.2, "radius": 0.3 },
      "Transform3D": { "position": { "x": 0, "y": 1.75, "z": -0.85 } }
    },
    {
      "uuid": "694c1ea0-07e8-4ac5-8939-b21228efbbdb",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Look with it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5, "maximum_ev100": 5, "adapt_to_bright": 4, "adapt_to_dark": 4 },
      "DepthOfField3D": { "focus_distance": 1.5, "sensor_height": 0.056, "blades": 6, "most_blur": 0.05 }
    },
    {
      "uuid": "333732cb-264b-4614-9723-42b09ffdbd50",
      "parent": "ab1cb1ca-7e9d-4388-b01e-bed923dabc3e",
      "name": "Look without it",
      "enabled": false,
      "Exposure3D": { "minimum_ev100": 5, "maximum_ev100": 5, "adapt_to_bright": 4, "adapt_to_dark": 4 }
    }
  ]
}
