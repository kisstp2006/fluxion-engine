using Fluxion.Plugins.ImmediateUI;

var options = GameApplicationOptions.FromArguments(args, new() { ShowConsole = false });
using var app = new GameApplication(options);
var dashboard = new {{Namespace}}.Dashboard(new {{Namespace}}.ProjectStore(app.Files));
app.Plugins.Service<ToolInterface>().Draw += dashboard.Draw;
app.Run();
