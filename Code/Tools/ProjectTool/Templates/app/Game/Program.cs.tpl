using Fluxion.Plugins.ImmediateUI;

var options = GameApplicationOptions.FromArguments(args, new() { ShowConsole = false });
using var app = new GameApplication(options);

var board = new {{Namespace}}.TaskBoard(new {{Namespace}}.TaskStore(app.Files));
app.Plugins.Service<ToolInterface>().Draw += board.Draw;
app.Run();
