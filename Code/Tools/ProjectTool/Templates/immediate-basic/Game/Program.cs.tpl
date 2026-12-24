using {{Namespace}};

// The interface is drawn by code in the game's state, so this starts it there.
using var application = new GameApplication(GameApplicationOptions.FromArguments(args));
application.SetState(new MainState());
application.Run();
