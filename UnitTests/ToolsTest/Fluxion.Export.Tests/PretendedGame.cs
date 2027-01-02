// SPDX-License-Identifier: MIT OR Apache-2.0
/// <summary>This program as though it were an exported game: it answers what an export asks of one, and plays as an environment variable says.</summary>
internal static class PretendedGame
{
    public const string Variable = "FLUXION_TEST_GAME", Well = "well", Faulty = "faulty", Ending = "ending";
    private const string MakesAhead = "--make-ahead", Plays = "--supervised";

    public static bool IsAsked(string[] arguments) => arguments.Contains(MakesAhead) || arguments.Contains(Plays);

    public static int Run(string[] arguments)
    {
        string After(string option) => arguments[Array.IndexOf(arguments, option) + 1];
        if (arguments.Contains(MakesAhead))
        {
            Directory.CreateDirectory(After(MakesAhead));
            Console.WriteLine("Info: Preparing 2 of 3: res://scenes/main.json");
            File.WriteAllText(Path.Combine(After(MakesAhead), "shader.bin"), "compiled");
            return 0;
        }
        Console.WriteLine("""{"log":"Info","text":"it opens","depth":0}""");
        switch (Environment.GetEnvironmentVariable(Variable))
        {
            case Ending:
                Console.Error.WriteLine("no card draws this");
                return 3;
            case Faulty:
                for (var time = 0; time < 2; time++) Console.WriteLine("""{"log":"Error","text":"the door has no key","depth":0}""");
                break;
        }
        // What a picture of a game would show is its folder.
        File.WriteAllText(After("--capture"), Directory.GetCurrentDirectory());
        return After("--frames") == "7" && arguments.Contains("--unseen") ? 0 : 4;
    }
}
