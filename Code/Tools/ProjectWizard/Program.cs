// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Plugins.ImmediateUI;
using Fluxion.ProjectWizard;

var options = GameApplicationOptions.FromArguments(args, new()
{
    Title = "Fluxion Project Wizard", Width = 1200, Height = 760,
    ProjectRoot = AppContext.BaseDirectory, Plugins = ["ImmediateUI"], ShowConsole = false,
});
using var app = new GameApplication(options);
app.Window?.SetSizeLimits(960, 600);
using var wizard = new Wizard(app);
app.AddEventListener(wizard.OnEvent);
app.Plugins.Service<ToolInterface>().Draw += wizard.Draw;
app.Run();
