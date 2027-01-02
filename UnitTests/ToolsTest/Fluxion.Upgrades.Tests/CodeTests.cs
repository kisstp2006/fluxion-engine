// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.Upgrades.Tests.Trial;

namespace Fluxion.Upgrades.Tests;

/// <summary>Names that change in C# code, by what they mean.</summary>
internal static class CodeTests
{
    /// <summary>Has one step change one file, and gives the file as it is then.</summary>
    private static string Changed(string code, Action<UpgradeJob> run)
    {
        var project = Project(("Game/Fox.cs", code));
        UpgradePlan.For(project, Engine, [new Step(run)]).Do();
        return Read(project, "Game/Fox.cs");
    }

    private static void Becomes(string code, string wanted, Action<UpgradeJob> run, string what) => Same(Changed(code, run), wanted, what);

    public static void RenamesMembers()
    {
        static void Tint(UpgradeJob job) => job.RenameMember("Made.Drawing.Sprite", "Tint", "Color");
        Becomes("class Fox { void Do(Sprite sprite) { sprite.Tint = 1; sprite.Shadow!.Tint = sprite.Tint; } }", "class Fox { void Do(Sprite sprite) { sprite.Color = 1; sprite.Shadow!.Color = sprite.Color; } }", Tint, "a property");
        Becomes("class Fox { int? Of(Sprite? sprite) => sprite?.Shadow?.Tint; }", "class Fox { int? Of(Sprite? sprite) => sprite?.Shadow?.Color; }", Tint, "behind a question mark");
        Becomes("class Fox { Sprite Made() => new() { Tint = 2 }; Sprite Other() => new Sprite { Tint = 3 }; }", "class Fox { Sprite Made() => new() { Color = 2 }; Sprite Other() => new Sprite { Color = 3 }; }", Tint, "as it is made");
        Becomes("class Fox { bool Is(Sprite sprite) => sprite is { Tint: 4 } && sprite is Sprite { Shadow: { Tint: 5 } }; }", "class Fox { bool Is(Sprite sprite) => sprite is { Color: 4 } && sprite is Sprite { Shadow: { Color: 5 } }; }", Tint, "in a pattern");
        Becomes("class Fox { string Name => nameof(Sprite.Tint); }", "class Fox { string Name => nameof(Sprite.Color); }", Tint, "its name");
        Becomes("class Flame : Sprite { int Twice => Tint * 2 + this.Tint + base.Tint; }", "class Flame : Sprite { int Twice => Color * 2 + this.Color + base.Color; }", Tint, "in a class that derives from it");
        Becomes("class Fox { void Do(Sprite[] all) { foreach (var each in all.Where(one => one.Tint > 1)) each.Tint++; } }", "class Fox { void Do(Sprite[] all) { foreach (var each in all.Where(one => one.Color > 1)) each.Color++; } }", Tint, "where the type is not written");
        Becomes("class Fox { Look Of(Look look) => look with { Tint = 6 }; }", "class Fox { Look Of(Look look) => look with { Color = 6 }; }", job => job.RenameMember("Made.Drawing.Look", "Tint", "Color"), "in a copy");
        Becomes("class Flame : Sprite { public override int Wide => 2; }", "class Flame : Sprite { public override int Width => 2; }", job => job.RenameMember("Made.Drawing.Sprite", "Wide", "Width"), "what a class has in its place");
        Becomes("class Fox { void Do(Sprite sprite) => sprite.Appear(); }", "class Fox { void Do(Sprite sprite) => sprite.Show(); }", job => job.RenameMember("Made.Drawing.Sprite", "Appear", "Show"), "a method");
    }

    public static void LeavesWhatMeansOther()
    {
        static void Tint(UpgradeJob job) => job.RenameMember("Made.Drawing.Sprite", "Tint", "Color");
        const string code = """
            /// <summary>Its Tint is its own.</summary>
            class Paper { public int Tint; }
            class Fox
            {
                int Tint; // Tint
                string Text => "sprite.Tint";
                int Of(Paper paper, Lantern lantern) { var Tint = paper.Tint + this.Tint; return Tint + lantern.Tint; }
            }
            """;
        var project = Project(("Game/Fox.cs", code));
        var plan = UpgradePlan.For(project, Engine, [new Step(Tint)]);
        Same(plan.Items.Count, 1, "only the engine's number is changed");
        Same(plan.Items[0].Id, UpgradeList.EngineItem, "the item");
    }

    public static void RenamesTypes()
    {
        static void Picture(UpgradeJob job) => job.RenameType("Made.Drawing.Image", "Made.Drawing.Picture");
        Becomes("class Fox { Image _image = new Image(); List<Image> _all = []; Made.Drawing.Image Of(object some) => (Image)some; }", "class Fox { Picture _image = new Picture(); List<Picture> _all = []; Made.Drawing.Picture Of(object some) => (Picture)some; }", Picture, "a type");
        Becomes("class Image { public int Size; } class Fox { Image? _image; }", "class Image { public int Size; } class Fox { Image? _image; }", Picture, "one of the game's own");
        static void Away(UpgradeJob job) => job.RenameType("Made.Pictures.Picture", "Made.Drawing.Picture");
        Becomes("using Made.Pictures;\nclass Fox { Made.Pictures.Picture? _one; }", "using Made.Pictures;\nclass Fox { Made.Drawing.Picture? _one; }", Away, "one that moved, named whole");
    }

    public static void KeepsAllElse()
    {
        static void Tint(UpgradeJob job) => job.RenameMember("Made.Drawing.Sprite", "Tint", "Color");
        Becomes("\uFEFF// Élő róka 🦊\r\nclass Fox\r\n{\r\n\tint Of(Sprite róka) => róka.Tint ;\r\n\r\n}", "\uFEFF// Élő róka 🦊\r\nclass Fox\r\n{\r\n\tint Of(Sprite róka) => róka.Color ;\r\n\r\n}".TrimStart('\uFEFF'), Tint, "line ends, letters and spaces");
        // A file that does not compile is changed where it can be understood.
        Becomes("class Fox { void Do(Sprite sprite) { sprite.Tint = ; Gone.Tint(); } ", "class Fox { void Do(Sprite sprite) { sprite.Color = ; Gone.Tint(); } ", Tint, "a file with a fault");
    }
}
