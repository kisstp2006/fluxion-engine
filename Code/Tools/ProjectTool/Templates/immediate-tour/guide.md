Look first at `Game/FirstWindowPage.cs`: a window, a text and two buttons, in ten lines. Then take the pages in the order of the list.

- **A page** is a class with a `Title` and a `Draw`, which runs once in each frame. Change a text in `Game/StatePage.cs`, start again, and the page and the code below it have both changed.
- **A page of your own:** copy `Game/PlacingPage.cs` to a new file whose name ends in `Page.cs`, name the class like the file, and add it to `Pages` in `Game/TourWindow.cs`.
- **The window around the pages** is drawn in the same way, by `Game/TourWindow.cs`. It is a script on `Tour` in `scenes/main.json`, where you can set how wide the list is.
- **How large the text is** says `scale` under `immediate_ui` in `project.fluxion`.
- **In a game of yours** a script does what `TourWindow` does: it adds a method to `Draw` of the `ToolInterface` as it starts, and takes it away as it stops.
