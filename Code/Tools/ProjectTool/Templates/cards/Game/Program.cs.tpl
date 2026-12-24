// The project's main scene is opened by itself: all of the game is in its things and the scripts on them.
using var application = new GameApplication(GameApplicationOptions.FromArguments(args));
application.Run();
