// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Fluxion.Renderer3D;

namespace Fluxion.MaterialGraphs.Tests;

/// <summary>Sheets of thousands of nodes: they are read and written while somebody draws a number, and no chain is too long.</summary>
static class ManyTests
{
    private const int Nodes = 2000, Tries = 60, Rounds = 10;
    /// <summary>What a frame has at 60 a second; a test computer may be busy with other things, so the best of the tries counts.</summary>
    private const double FrameMilliseconds = 16;

    /// <summary>A sheet of noises, sums and mixes, with a wire and a half for each node.</summary>
    public static string Sheet(int nodes)
    {
        var text = new StringBuilder();
        for (var index = 0; index < nodes; index++)
        {
            var place = $"xpos=\"{index % 40}\" ypos=\"{index / 40}\"";
            text.Append(index < 4 ? $"<noise2d name=\"n{index}\" type=\"float\" {place}><input name=\"pivot\" type=\"float\" value=\"0.{index}\" /></noise2d>\n"
                : (index % 4) switch
                {
                    0 => $"<add name=\"n{index}\" type=\"float\" {place}><input name=\"in1\" type=\"float\" nodename=\"n{index - 1}\" /><input name=\"in2\" type=\"float\" nodename=\"n{index - 3}\" /></add>\n",
                    1 => $"<multiply name=\"n{index}\" type=\"float\" {place}><input name=\"in1\" type=\"float\" nodename=\"n{index - 1}\" /><input name=\"in2\" type=\"float\" value=\"0.{index}\" /></multiply>\n",
                    2 => $"<mix name=\"n{index}\" type=\"float\" {place}><input name=\"fg\" type=\"float\" nodename=\"n{index - 1}\" /><input name=\"bg\" type=\"float\" nodename=\"n{index - 2}\" /><input name=\"mix\" type=\"float\" value=\"0.25\" /></mix>\n",
                    _ => $"<sin name=\"n{index}\" type=\"float\" {place}><input name=\"in\" type=\"float\" nodename=\"n{index - 1}\" /></sin>\n",
                });
        }
        return text.Append($"<open_pbr_surface name=\"skin\" type=\"surfaceshader\"><input name=\"base_metalness\" type=\"float\" nodename=\"n{nodes - 1}\" /></open_pbr_surface>").ToString();
    }

    private static double Best(Action run)
    {
        var best = double.MaxValue;
        for (var index = 0; index < Tries; index++)
        {
            var started = Stopwatch.GetTimestamp();
            run();
            best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        return best;
    }

    public static void Run()
    {
        var text = Sheet(Nodes);
        var first = Stopwatch.GetTimestamp();
        var graph = Graphs.Read(text);
        var written = Graphs.Write(graph, isBeingEdited: true);
        var opened = Stopwatch.GetElapsedTime(first).TotalMilliseconds;
        Expect.Equal(Graphs.Problems(graph), "", "a large sheet is right");
        var bytes = Encoding.UTF8.GetBytes($"<materialx version=\"1.39\">{text}</materialx>");
        var markup = Best(() => Fluxion.SceneText.MarkupText.Read(bytes, "one"));
        var (read, write) = (double.MaxValue, double.MaxValue);
        // Measured again where other programs have the processor meanwhile.
        for (var round = 0; round < Rounds && read + write >= FrameMilliseconds; round++)
            (read, write) = (Math.Min(read, Best(() => Graphs.Read(text))), Math.Min(write, Best(() => Graphs.Write(graph, isBeingEdited: true))));
        first = Stopwatch.GetTimestamp();
        Expect.True(Graphs.Fault(MaterialX.Target, written.Shader!) is null, "and drawn");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {Nodes} nodes: the first time {opened:0.0} ms, read {read:0.0} ms (its text {markup:0.0}), written {write:0.0} ms, compiled {Stopwatch.GetElapsedTime(first).TotalMilliseconds:0} ms"));
        Expect.True(read + write < FrameMilliseconds, $"{Nodes} nodes are read and written within a frame: {read:0.0} and {write:0.0} ms");
        // Chains as long as calls cannot be deep.
        const int Long = 20000;
        var chain = new StringBuilder("<noise2d name=\"c0\" type=\"float\" />");
        for (var index = 1; index <= Long; index++) chain.Append($"<sin name=\"c{index}\" type=\"float\"><input name=\"in\" type=\"float\" nodename=\"c{index - 1}\" /></sin>");
        chain.Append($"<open_pbr_surface name=\"skin\" type=\"surfaceshader\"><input name=\"base_metalness\" type=\"float\" nodename=\"c{Long}\" /></open_pbr_surface>");
        Expect.Equal(Graphs.Write(Graphs.Read(chain.ToString())).Shader!.Split(" = sin").Length - 1 > 0, true, $"a chain of {Long} nodes is written");
        chain.Clear().Append("""
            <nodedef name="ND_step" node="step"><input name="in" type="float" value="1" /><output name="out" type="float" /></nodedef>
            <nodegraph name="NG_step" nodedef="ND_step"><sin name="s" type="float"><input name="in" type="float" interfacename="in" /></sin><output name="out" type="float" nodename="s" /></nodegraph>
            <noise2d name="c0" type="float" />
            """);
        const int LongOfFunctions = 4000;
        for (var index = 1; index <= LongOfFunctions; index++) chain.Append($"<step name=\"c{index}\" type=\"float\"><input name=\"in\" type=\"float\" nodename=\"c{index - 1}\" /></step>");
        chain.Append($"<open_pbr_surface name=\"skin\" type=\"surfaceshader\"><input name=\"base_metalness\" type=\"float\" nodename=\"c{LongOfFunctions}\" /></open_pbr_surface>");
        Expect.True(Graphs.Write(Graphs.Read(chain.ToString())).Shader!.Contains($"s_{LongOfFunctions} = "), $"and one of {LongOfFunctions} functions");
    }
}
