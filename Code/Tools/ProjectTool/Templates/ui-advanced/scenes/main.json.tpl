{
  "{{SceneHeader}}": {{SceneVersion}},
  "entities": [
    {
      "name": "Screen", "uuid": "4e512da0-2264-4bbe-a0f7-adc693c288d3",
      "Control": {"theme": "{{Asset:Assets/Theme.json}}", "type_variation": "Backdrop"},
      "CanvasLayer": {},
      "CenterContainer": {},
      "PanelContainer": {},
      "scripts": [
        {
          "type": "{{Namespace}}.OrderForm",
          "Quantity": "ada723c6-260e-46e4-a0f6-34f8812b7e26",
          "Gift": "826d4154-9ab9-4dd6-ae81-fe282c66ed26",
          "Shipping": "6b2daf81-4e3c-4e97-9d26-f18c75bae402",
          "ReviewButton": "2fc44376-751b-479d-a115-5956af2dff68",
          "Heading": "382c53a6-4b5e-4b71-ac03-f44e1da7066e",
          "Status": "0a4cf648-9eb4-42ab-a28f-8131e3ddd46b",
          "QuantityLabel": "2cdb333f-6575-4f67-ae37-7fdbf4634662",
          "Items": "8723daa5-6bae-4b50-aec7-621ecc29ca5d",
          "DeliveryLabel": "b811be10-aede-4666-affd-333d5fc90fdb",
          "Cost": "123ac68a-b6f8-40db-aad6-9d1d10ef9964"
        }
      ]
    },
    {
      "name": "Card", "uuid": "091089d7-3133-45e6-a492-dfb18948c436",
      "parent": "4e512da0-2264-4bbe-a0f7-adc693c288d3",
      "Control": {"width": {"mode": "fixed", "value": 550}},
      "BoxContainer": {"separation": 14},
      "PanelContainer": {}
    },
    {
      "name": "Header", "uuid": "8c2ab78d-d767-4769-a308-24898efa4b2d",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 76}},
      "BoxContainer": {"direction": "horizontal", "alignment_y": "center", "separation": 16}
    },
    {
      "name": "Title", "uuid": "ad954aa1-f5ed-4224-a0b3-9089dccd4bc9",
      "parent": "8c2ab78d-d767-4769-a308-24898efa4b2d",
      "Control": {"width": {"mode": "grow"}},
      "BoxContainer": {"separation": 3}
    },
    {
      "name": "Heading", "uuid": "382c53a6-4b5e-4b71-ac03-f44e1da7066e",
      "parent": "ad954aa1-f5ed-4224-a0b3-9089dccd4bc9",
      "Control": {"type_variation": "Heading"},
      "Label": {"text": "Order summary"}
    },
    {
      "name": "Status", "uuid": "0a4cf648-9eb4-42ab-a28f-8131e3ddd46b",
      "parent": "ad954aa1-f5ed-4224-a0b3-9089dccd4bc9",
      "Control": {"type_variation": "Hint"},
      "Label": {"text": "Linen notebook    /    $12.50 each"}
    },
    {
      "name": "Parcel", "uuid": "36a9045f-de5b-4d22-aa83-537c6969d52a",
      "parent": "8c2ab78d-d767-4769-a308-24898efa4b2d",
      "Control": {"width": {"mode": "fixed", "value": 78}, "height": {"mode": "fixed", "value": 78}},
      "TextureRect": {"texture": "{{Asset:Assets/Parcel.png}}", "stretch": "contain"}
    },
    {
      "name": "Choices", "uuid": "d7040130-cc1c-4334-ae6d-74e51ee31900",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 44}},
      "BoxContainer": {"direction": "horizontal", "alignment_y": "center", "separation": 12}
    },
    {
      "name": "Pickup", "uuid": "5a1c9e70-3f2b-4d86-8c15-e07b64a9d3f1",
      "parent": "d7040130-cc1c-4334-ae6d-74e51ee31900",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "grow"}},
      "Button": {"text": "Pickup"},
      "Focus": {},
      "scripts": [ { "type": "{{Namespace}}.Delivery" } ],
      "connections": [ { "on": "Button.Pressed", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.Choose", "with": { "delivery": { "sender": true } } } ]
    },
    {
      "name": "Standard", "uuid": "6b2daf81-4e3c-4e97-9d26-f18c75bae402",
      "parent": "d7040130-cc1c-4334-ae6d-74e51ee31900",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "grow"}},
      "Button": {"text": "Standard", "button_pressed": true},
      "Focus": {},
      "scripts": [ { "type": "{{Namespace}}.Delivery", "Cost": 4.5 } ],
      "connections": [ { "on": "Button.Pressed", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.Choose", "with": { "delivery": { "sender": true } } } ]
    },
    {
      "name": "Express", "uuid": "7c3eb092-5f4d-4fa8-ae37-029d86cbf513",
      "parent": "d7040130-cc1c-4334-ae6d-74e51ee31900",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "grow"}},
      "Button": {"text": "Express"},
      "Focus": {},
      "scripts": [ { "type": "{{Namespace}}.Delivery", "Cost": 9.5 } ],
      "connections": [ { "on": "Button.Pressed", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.Choose", "with": { "delivery": { "sender": true } } } ]
    },
    {
      "name": "QuantityLabel", "uuid": "2cdb333f-6575-4f67-ae37-7fdbf4634662",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"type_variation": "Body"},
      "Label": {"text": "Quantity    2"}
    },
    {
      "name": "Quantity", "uuid": "ada723c6-260e-46e4-a0f6-34f8812b7e26",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 22}, "tooltip_text": "Drag or use the arrow keys to change quantity."},
      "Slider": {"min": 1, "max": 10, "step": 1, "value": 2},
      "Focus": {},
      "connections": [ { "on": "Slider.ValueChanged", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.SetQuantity", "with": { "quantity": { "from": "Value" } } } ]
    },
    {
      "name": "Gift", "uuid": "826d4154-9ab9-4dd6-ae81-fe282c66ed26",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 42}},
      "CheckBox": {"text": "Gift wrapping     + $3.00"},
      "Focus": {},
      "connections": [ { "on": "Button.Toggled", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.SetGift", "with": { "gift": { "from": "Checked" } } } ]
    },
    {
      "name": "Pricing", "uuid": "a5068f1c-f423-427c-a450-e38168351d8f",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 36}},
      "BoxContainer": {"direction": "horizontal", "alignment_y": "center", "separation": 16}
    },
    {
      "name": "Items", "uuid": "8723daa5-6bae-4b50-aec7-621ecc29ca5d",
      "parent": "a5068f1c-f423-427c-a450-e38168351d8f",
      "Control": {"type_variation": "Hint", "width": {"mode": "grow"}},
      "Label": {"text": "Subtotal    $25.00"}
    },
    {
      "name": "Delivery", "uuid": "b811be10-aede-4666-affd-333d5fc90fdb",
      "parent": "a5068f1c-f423-427c-a450-e38168351d8f",
      "Control": {"type_variation": "Hint"},
      "Label": {"text": "Standard    $4.50"}
    },
    {
      "name": "Footer", "uuid": "814ac9c1-8055-4965-a067-ef83a6ca60f0",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 36}},
      "BoxContainer": {"direction": "horizontal", "alignment_y": "center", "separation": 16}
    },
    {
      "name": "Total", "uuid": "b4a02046-2011-4b10-ad02-ff5f5f619204",
      "parent": "814ac9c1-8055-4965-a067-ef83a6ca60f0",
      "Control": {"type_variation": "Metric", "width": {"mode": "grow"}},
      "Label": {"text": "Total"}
    },
    {
      "name": "Cost", "uuid": "123ac68a-b6f8-40db-aad6-9d1d10ef9964",
      "parent": "814ac9c1-8055-4965-a067-ef83a6ca60f0",
      "Control": {"type_variation": "Price"},
      "Label": {"text": "$29.50"}
    },
    {
      "name": "Review", "uuid": "2fc44376-751b-479d-a115-5956af2dff68",
      "parent": "091089d7-3133-45e6-a492-dfb18948c436",
      "Control": {"width": {"mode": "grow"}, "height": {"mode": "fixed", "value": 44}, "type_variation": "Primary"},
      "Button": {"text": "Review order"},
      "Focus": {},
      "connections": [ { "on": "Button.Pressed", "to": "4e512da0-2264-4bbe-a0f7-adc693c288d3", "call": "{{Namespace}}.OrderForm.Review" } ]
    }
  ]
}
