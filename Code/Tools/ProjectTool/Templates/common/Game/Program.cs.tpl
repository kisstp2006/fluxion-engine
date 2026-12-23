using {{Namespace}};

var options = GameApplicationOptions.FromArguments(args);
using var application = new GameApplication(options);
application.SetState(new MainState());
application.Run();
