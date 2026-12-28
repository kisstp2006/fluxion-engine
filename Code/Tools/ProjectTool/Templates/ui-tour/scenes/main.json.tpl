{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "uuid": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Window",
      "Control": { "type_variation": "Window" },
      "CanvasLayer": {},
      "PanelContainer": {},
      "BoxContainer": { "direction": "horizontal" },
      "scripts": [ { "type": "{{Namespace}}.PageMenu", "OpenPage": "336bff2a-b39f-42d0-b8f0-b7dfd7e88ae3", "OpenButton": "6a1f94a0-0a8c-44db-b82b-86edfe93a731" } ]
    },
    {
      "uuid": "9db18de0-9ec2-49dd-8c08-822412a6696b", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Menu",
      "Control": { "width": { "mode": "fixed", "value": 232 }, "height": { "mode": "grow" }, "type_variation": "Menu" },
      "PanelContainer": {},
      "BoxContainer": { "separation": 6 }
    },
    { "uuid": "db662dd6-c449-415e-96f6-7804623e880f", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Title", "Control": { "type_variation": "Heading" }, "MarginContainer": { "margin": { "left": 14 } }, "Label": { "text": "Interface" } },
    { "uuid": "8663f605-644b-463e-8602-5857afa2c2b9", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Gap", "Control": { "height": { "mode": "fixed", "value": 10 } } },
    {
      "uuid": "6a1f94a0-0a8c-44db-b82b-86edfe93a731", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Boxes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "Boxes", "alignment": "left", "button_pressed": true },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "336bff2a-b39f-42d0-b8f0-b7dfd7e88ae3", "button": { "sender": true } } } ]
    },
    {
      "uuid": "625f3b67-5999-45a5-97da-add7d299fee9", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Text and pictures",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "Text and pictures", "alignment": "left" },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "db6d624d-bfa8-40b8-8c18-83c303bea29d", "button": { "sender": true } } } ]
    },
    {
      "uuid": "785bb7a5-0289-492c-9708-c472c0b9f413", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Buttons",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "Buttons", "alignment": "left" },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "1a3517a3-91d7-4c35-8609-705fb9e431a6", "button": { "sender": true } } } ]
    },
    {
      "uuid": "69839940-8754-4e7e-b8c1-006d8e02392d", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Fields",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "Fields", "alignment": "left" },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "d5a2c74c-ad2b-4b11-84f3-38d921ebb0da", "button": { "sender": true } } } ]
    },
    {
      "uuid": "c2b24430-3f23-4580-afc4-22ed257bce4b", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "A list",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "A list", "alignment": "left" },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "3786474a-0f3e-4a5b-8af0-943a045bde0a", "button": { "sender": true } } } ]
    },
    {
      "uuid": "515fe748-9165-4276-8f33-2ca14e5d69ad", "parent": "9db18de0-9ec2-49dd-8c08-822412a6696b", "name": "Themes",
      "Control": { "width": { "mode": "grow" }, "type_variation": "MenuButton" },
      "Button": { "text": "Themes", "alignment": "left" },
      "connections": [ { "on": "Button.Pressed", "to": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "call": "{{Namespace}}.PageMenu.Show", "with": { "page": "6d7a67b9-a94a-444b-aff7-05033e496855", "button": { "sender": true } } } ]
    },
    { "uuid": "336bff2a-b39f-42d0-b8f0-b7dfd7e88ae3", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Boxes page", "instance": "{{Asset:scenes/pages/boxes.json}}" },
    { "uuid": "db6d624d-bfa8-40b8-8c18-83c303bea29d", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Text and pictures page", "enabled": false, "instance": "{{Asset:scenes/pages/text.json}}" },
    { "uuid": "1a3517a3-91d7-4c35-8609-705fb9e431a6", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Buttons page", "enabled": false, "instance": "{{Asset:scenes/pages/buttons.json}}" },
    { "uuid": "d5a2c74c-ad2b-4b11-84f3-38d921ebb0da", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Fields page", "enabled": false, "instance": "{{Asset:scenes/pages/fields.json}}" },
    { "uuid": "3786474a-0f3e-4a5b-8af0-943a045bde0a", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "A list page", "enabled": false, "instance": "{{Asset:scenes/pages/list.json}}" },
    { "uuid": "6d7a67b9-a94a-444b-aff7-05033e496855", "parent": "1c445a78-f267-46a1-9928-cde2df0b2ba7", "name": "Themes page", "enabled": false, "instance": "{{Asset:scenes/pages/themes.json}}" }
  ]
}
