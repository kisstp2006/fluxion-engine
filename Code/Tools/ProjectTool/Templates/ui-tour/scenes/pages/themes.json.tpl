{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "d246a430-871b-4f55-80b5-ec2f0a6dabcb", "name": "Themes",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" }, "type_variation": "Page" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 },
      "scripts": [ { "type": "{{Namespace}}.ThemeSwitch", "Light": "{{Asset:Assets/Light.json}}", "Dark": "{{Asset:Assets/Dark.json}}" } ]
    },
    {
      "uuid": "b4ebec56-6f99-4414-9ef6-9d35d7e52f53", "parent": "d246a430-871b-4f55-80b5-ec2f0a6dabcb", "name": "Head",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "alignment_y": "center" }
    },
    { "uuid": "6dce1ef2-9e14-4d2f-96da-fb334fc96473", "parent": "b4ebec56-6f99-4414-9ef6-9d35d7e52f53", "name": "Title", "Control": { "width": { "mode": "grow" }, "type_variation": "Heading" }, "Label": { "text": "Themes" } },
    { "uuid": "ffc50404-0ae2-472c-a08a-7974f17ac04a", "parent": "b4ebec56-6f99-4414-9ef6-9d35d7e52f53", "name": "Files", "Control": { "type_variation": "Hint" }, "Label": { "text": "scenes/pages/themes.json, Game/ThemeSwitch.cs" } },
    {
      "uuid": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "parent": "d246a430-871b-4f55-80b5-ec2f0a6dabcb", "name": "Example",
      "Control": { "width": { "mode": "grow" }, "height": { "mode": "grow" } },
      "PanelContainer": {},
      "BoxContainer": { "separation": 18 }
    },
    {
      "uuid": "4be7800d-93ae-4a19-8f00-b8e7ba81b801", "parent": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "name": "Dark",
      "Control": {},
      "CheckBox": { "text": "Dark theme" },
      "connections": [ { "on": "Button.Toggled", "to": "d246a430-871b-4f55-80b5-ec2f0a6dabcb", "call": "{{Namespace}}.ThemeSwitch.ShowDark", "with": { "dark": { "from": "Checked" } } } ]
    },
    {
      "uuid": "15a220ae-b32e-443d-bb76-2a97937deb2e", "parent": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "name": "Buttons",
      "Control": { "width": { "mode": "grow" } },
      "BoxContainer": { "direction": "horizontal", "separation": 12 }
    },
    { "uuid": "8f44d39d-cb12-4613-81ab-78db95397f38", "parent": "15a220ae-b32e-443d-bb76-2a97937deb2e", "name": "Button", "Control": {}, "Button": { "text": "Button" } },
    { "uuid": "48a6a844-d632-4b6a-b7e1-2666c4116675", "parent": "15a220ae-b32e-443d-bb76-2a97937deb2e", "name": "Primary", "Control": { "type_variation": "Primary" }, "Button": { "text": "Primary" } },
    { "uuid": "1057b7fc-a279-4f0b-879e-c8fdabbdb1ff", "parent": "15a220ae-b32e-443d-bb76-2a97937deb2e", "name": "Disabled", "Control": {}, "Button": { "text": "Disabled", "disabled": true } },
    { "uuid": "a1aed835-15b2-483b-bef6-8e1899cdc9fa", "parent": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "name": "Field", "Control": { "width": { "mode": "grow" } }, "LineEdit": { "placeholder_text": "A line of text" } },
    { "uuid": "3a227a3d-6576-4d1b-9835-2b6110c5fff2", "parent": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "name": "Slider", "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 18 } }, "Slider": { "value": 60 } },
    { "uuid": "7564ca6f-9f34-41c2-a22a-48cc023c7d2d", "parent": "11cb1aa1-1906-4f50-9a97-5dfb5e076325", "name": "Bar", "Control": { "width": { "mode": "grow" }, "height": { "mode": "fixed", "value": 26 } }, "ProgressBar": { "value": 60 } },
    {
      "uuid": "3f7f29df-ff7d-4dd4-842c-92e76f91488d", "parent": "d246a430-871b-4f55-80b5-ec2f0a6dabcb", "name": "Notes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "Notes" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "5c977ed1-4367-4731-ad76-b85e66fddfc9", "parent": "3f7f29df-ff7d-4dd4-842c-92e76f91488d", "name": "Note 1", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "A theme is a file with the look of each kind of control. Assets/Light.json has all of it, and Assets/Dark.json only the colours that differ." } },
    { "uuid": "c9e2869a-e19d-4e22-86fd-89dd763a8d8d", "parent": "3f7f29df-ff7d-4dd4-842c-92e76f91488d", "name": "Note 2", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "The project's settings name the light one for the whole game. A Theme on a Control counts for it and for all that is in it." } },
    { "uuid": "a57e74ba-c558-407b-9d7b-6e134ed1970d", "parent": "3f7f29df-ff7d-4dd4-842c-92e76f91488d", "name": "Note 3", "Control": { "width": { "mode": "grow" } }, "Label": { "text": "Start the game with \"fluxion run .\" and change a colour in Assets/Light.json: it is seen as soon as the file is saved." } }
  ]
}
