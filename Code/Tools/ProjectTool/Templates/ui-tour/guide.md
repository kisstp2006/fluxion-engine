Open `scenes/main.json` in the editor: the window is a menu and six pages. Each page is a scene of its own in `scenes/pages`, which you can open alone. What is written below the example says how it is made, and at the top right stand the files to open.

- **Look first at** `scenes/pages/boxes.json`: change the `Separation` of `Shares`, or the `Width` of `Fixed`, and see what moves.
- **What a click does** is a connection: select `Hide` in `scenes/pages/buttons.json` and look at its `Connections`.
- **A page of your own:** copy a scene in `scenes/pages`, put it below `Window` in `scenes/main.json`, switched off, and copy a button of the menu. Name the page in the button's connection; `Game/PageMenu.cs` does the rest.
- **Colours and sizes** stand in `Assets/Light.json`. `Assets/Dark.json` has only the colours that differ, as the light theme is the project's own.
