// Starts the game, which opens its main scene. What happens there is done by the scripts on the things in it.
using var application = new GameApplication(GameApplicationOptions.FromArguments(args));
application.Run();
