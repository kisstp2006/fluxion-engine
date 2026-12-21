using Fluxion.Plugins.ImmediateUI;

var options = GameApplicationOptions.FromArguments(args, new()
{
    Title = {{Title}}, Width = 780, Height = 580, ShowConsole = false,
});
using var app = new GameApplication(options);
app.Window?.SetSizeLimits(520, 400);

var board = new {{Namespace}}.TaskBoard(new {{Namespace}}.TaskStore(app.Files));
app.Plugins.Service<ToolInterface>().Draw += board.Draw;
app.Run();
