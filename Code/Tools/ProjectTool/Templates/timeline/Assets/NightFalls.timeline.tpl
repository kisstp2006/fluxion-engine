{
  "fluxion_timeline": 1,
  "length": 12,
  "rate": 30,
  "at_end": "hold",
  "roles": {
    "sky": { "entity": "3f7cae52-fcd6-4dd7-b7bf-27da72b21bf6", "name": "Sky" },
    "sun": { "entity": "d2b80425-23ed-4a61-aa7e-8249316658b1", "name": "Sun" },
    "camera": { "entity": "82bd36d1-a821-46da-aa2a-2eaf6d31e104", "name": "Camera" },
    "lamp": { "entity": "61145a49-c719-4507-a798-b5b1e4fd9a7a", "name": "Lamp light" },
    "door": { "entity": "ae6b08cc-3eb4-4306-a1f9-4b57ecae1675", "name": "Door" },
    "room": { "entity": "e74f9f7f-3679-44b6-a6e7-b68c313583ac", "name": "Room light" },
    "stars": { "entity": "6e817f20-e48c-4027-b1d6-162544d920f7", "name": "Stars" }
  },
  "tracks": {
    "sun_sinks": { "kind": "property", "role": "sun", "field": "Transform3D.rotation", "keys": [
      { "time": 0, "value": [-0.2725, 0.4031, 0.1271, 0.8644] },
      { "time": 6.5, "value": [-0.0201, 0.6426, 0.0168, 0.7658] }
    ] },
    "sun_strength": { "kind": "property", "role": "sun", "field": "DirectionalLight3D.illuminance", "keys": [
      { "time": 0, "value": 1600, "out": [3.5, 0] },
      { "time": 6.5, "value": 0, "in": [-1.5, 0] }
    ] },
    "sun_colour": { "kind": "property", "role": "sun", "field": "DirectionalLight3D.color", "keys": [
      { "time": 0, "value": "#fff0d8" },
      { "time": 3, "value": "#ffc080" },
      { "time": 6, "value": "#ff7040" }
    ] },
    "sky_colour": { "kind": "property", "role": "sky", "field": "World3D.background", "keys": [
      { "time": 0, "value": [0.36, 0.56, 0.72, 1] },
      { "time": 4, "value": [0.7, 0.33, 0.16, 1] },
      { "time": 6, "value": [0.2, 0.09, 0.14, 1] },
      { "time": 7.5, "value": [0.012, 0.02, 0.05, 1] }
    ] },
    "sky_light": { "kind": "property", "role": "sky", "field": "Environment.ambient_intensity", "keys": [
      { "time": 0, "value": 180 },
      { "time": 7.5, "value": 3, "in": [-4, 0] }
    ] },
    "eye_opens": { "kind": "property", "role": "camera", "field": "Exposure3D.ev100", "keys": [
      { "time": 2, "value": 9 },
      { "time": 7.5, "value": 4.5 }
    ] },
    "lamp_flickers": { "kind": "switch", "role": "lamp", "keys": [
      { "time": 0, "value": false },
      { "time": 6, "value": true },
      { "time": 6.1, "value": false },
      { "time": 6.4, "value": true },
      { "time": 6.5, "value": false },
      { "time": 6.7, "value": true }
    ] },
    "lamp_strength": { "kind": "property", "role": "lamp", "field": "SpotLight3D.intensity", "keys": [
      { "time": 6.7, "value": 500 },
      { "time": 7.5, "value": 1500 }
    ] },
    "door_opens": { "kind": "property", "role": "door", "field": "Transform3D.rotation", "keys": [
      { "time": 8, "value": [0, 0, 0, 1], "out": [0.6, 0] },
      { "time": 9.4, "value": [0, -0.766, 0, 0.6428], "in": [-0.6, 0] }
    ] },
    "door_sound": { "kind": "sound", "role": "door", "blocks": [
      { "id": "creak", "at": 8, "sound": "{{Asset:Assets/DoorMoves.wav}}" }
    ] },
    "room_light": { "kind": "property", "role": "room", "field": "PointLight3D.intensity", "keys": [
      { "time": 8, "value": 0 },
      { "time": 9, "value": 2000 }
    ] },
    "stars_hear": { "kind": "event", "role": "stars", "marks": [
      { "at": 0, "name": "day", "always": true },
      { "at": 9.6, "name": "night", "always": true }
    ] }
  }
}
