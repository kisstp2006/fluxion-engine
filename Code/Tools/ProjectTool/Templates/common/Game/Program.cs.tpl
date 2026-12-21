using {{Namespace}};

var options = GameApplicationOptions.FromArguments(args, new() { Title = {{Title}} });
using var application = new GameApplication(options);
application.SetState(new MainState());
application.Run();
