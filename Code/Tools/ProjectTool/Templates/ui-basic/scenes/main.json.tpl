{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "name": "Screen", "uuid": "234fdf3a-e10e-4822-abdf-4a48e0605d47",
      "Control": {"theme": "{{Asset:Assets/Theme.json}}", "type_variation": "Backdrop"},
      "CanvasLayer": {},
      "CenterContainer": {},
      "PanelContainer": {},
      "scripts": [
        {
          "type": "{{Namespace}}.ReadingPage",
          "Size": "3bfd701a-e4be-47a2-ae0c-3a4716919b97",
          "SizeLabel": "9ca44bcb-02d4-439a-a0a0-3d599e654844",
          "Dark": "96d0fe3b-7e66-4878-adf3-d025bc6b94a5",
          "Paper": "5c3c2808-1633-4c9b-a59d-ce66c6e79a76",
          "Excerpt": "dd2b5ff2-17aa-40e4-a09a-06bbb32990cb"
        }
      ]
    },
    {
      "name": "Card", "uuid": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "parent": "234fdf3a-e10e-4822-abdf-4a48e0605d47",
      "Control": {"width": {"mode": "fixed", "value": 490}},
      "BoxContainer": {"separation": 16},
      "PanelContainer": {}
    },
    {
      "name": "Header", "uuid": "e5254158-49bb-44c9-a091-fdd5504064db",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 56}},
      "BoxContainer": {"direction": "horizontal", "alignment_y": "center", "separation": 16}
    },
    {
      "name": "Book", "uuid": "9adbfe49-e584-41d2-a49d-1ae844d3ea97",
      "parent": "e5254158-49bb-44c9-a091-fdd5504064db",
      "Control": {"width": {"mode": "fixed", "value": 52}, "height": {"mode": "fixed", "value": 52}},
      "TextureRect": {"texture": "{{Asset:Assets/Book.png}}", "stretch": "contain"}
    },
    {
      "name": "Heading", "uuid": "9437815c-c642-4669-a061-72d080d4ea0a",
      "parent": "e5254158-49bb-44c9-a091-fdd5504064db",
      "Control": {"type_variation": "Heading"},
      "Label": {"text": "Reading settings"}
    },
    {
      "name": "Preview", "uuid": "5c3c2808-1633-4c9b-a59d-ce66c6e79a76",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 130}},
      "PanelContainer": {},
      "ThemeOverride": {"override_background": true, "background": {"r": 1, "g": 0.9764706, "b": 0.92941177, "a": 1}, "override_corners": true, "corner_radius": 12, "override_padding": true, "padding": {"left": 18, "top": 10, "right": 18, "bottom": 10}},
      "BoxContainer": {"alignment_y": "center"}
    },
    {
      "name": "Excerpt", "uuid": "dd2b5ff2-17aa-40e4-a09a-06bbb32990cb",
      "parent": "5c3c2808-1633-4c9b-a59d-ce66c6e79a76",
      "Control": {"width": {"mode": "grow"}},
      "Label": {"text": "Morning light spilled over the rooftops as the city slowly woke up."},
      "ThemeOverride": {"override_font_size": true, "font_size": 20, "override_font_color": true, "font_color": {"r": 0.15686275, "g": 0.21176471, "b": 0.25882354, "a": 1}}
    },
    {
      "name": "SizeLabel", "uuid": "9ca44bcb-02d4-439a-a0a0-3d599e654844",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"type_variation": "Body"},
      "Label": {"text": "Text size    20 px"}
    },
    {
      "name": "Size", "uuid": "3bfd701a-e4be-47a2-ae0c-3a4716919b97",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 20}},
      "Slider": {"min": 14, "max": 26, "step": 1, "value": 20},
      "Focus": {},
      "connections": [ { "on": "Slider.ValueChanged", "to": "234fdf3a-e10e-4822-abdf-4a48e0605d47", "call": "{{Namespace}}.ReadingPage.ShowSize", "with": { "size": { "from": "Value" } } } ]
    },
    {
      "name": "Dark", "uuid": "96d0fe3b-7e66-4878-adf3-d025bc6b94a5",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 40}},
      "CheckBox": {"text": "Dark paper", "checked": false},
      "Focus": {},
      "connections": [ { "on": "Button.Toggled", "to": "234fdf3a-e10e-4822-abdf-4a48e0605d47", "call": "{{Namespace}}.ReadingPage.ShowDark", "with": { "dark": { "from": "Checked" } } } ]
    },
    {
      "name": "Reset", "uuid": "e9408104-9265-4fb7-afd0-88dbaa810743",
      "parent": "43cfe1cb-6f44-477e-abed-fbbe36345f09",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 44}, "type_variation": "Primary"},
      "Button": {"text": "Restore defaults"},
      "Focus": {},
      "connections": [ { "on": "Button.Pressed", "to": "234fdf3a-e10e-4822-abdf-4a48e0605d47", "call": "{{Namespace}}.ReadingPage.Reset" } ]
    }
  ]
}
