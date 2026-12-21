using Fluxion.Plugins.ImmediateUI;

var options = GameApplicationOptions.FromArguments(args, new()
{
    Title = {{Title}}, Width = 1280, Height = 800, ShowConsole = false,
});
using var app = new GameApplication(options);
app.Window?.SetSizeLimits(960, 600);
var dashboard = new {{Namespace}}.Dashboard(new {{Namespace}}.ProjectStore(app.Files));
app.Plugins.Service<ToolInterface>().Draw += dashboard.Draw;
app.Run();
