// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>What a scene's connections name by a graph's file, as <c>uid://….Opened</c>: the messages of its own, and those of its
/// functions that its author offers to others.</summary>
internal sealed unsafe class GraphParts(Graphs graphs) : IPartByAsset
{
    public PartMessage? FindMessage(AssetId file, string name, out string wrong)
    {
        if (GraphOf(file, out wrong) is not { } graph) return null;
        if (Array.Find(graph.Messages, message => message.Name == name) is { } message) return new(new Said(graph, message), Described(message));
        wrong = $"{graph.Path} has no message \"{name}\"";
        return null;
    }

    public PartMethod? FindMethod(AssetId file, string name, out string wrong)
    {
        if (GraphOf(file, out wrong) is not { } graph) return null;
        if (!graph.Functions.TryGetValue(name, out var function)) wrong = $"{graph.Path} has no function \"{name}\"";
        else if (!function.IsConnectable) wrong = $"\"{name}\" of {graph.Path} is not offered to others: the graph has to say that it is";
        else
        {
            var parameters = function.Parameters.Select(static parameter => new ApiParameter(parameter.Name, NameOf(parameter.Type), DefaultOf(parameter)));
            return new(graph.Path, name, [.. parameters], function.Result.IsNull ? 0 : function.Result.Size, thing => GraphScript.Of(thing, file), Call);
        }
        return null;

        void Call(Script script, void** given, void* result)
        {
            // A call that was put off may find that the graph was read again meanwhile, and what it takes is another thing now.
            if (script is GraphScript on && on.Known(name) == function) on.Run(function, given, result);
        }
    }

    private Graph? GraphOf(AssetId file, out string wrong)
    {
        wrong = "";
        try
        {
            var graph = graphs.Load(file);
            if (graph.HasCode) return graph;
            wrong = $"{graph.Path} does not compile";
        }
        catch (Exception failure) when (failure is InvalidOperationException or IOException or Fluxion.Vfs.VfsException)
        {
            wrong = failure.Message;
        }
        return null;
    }

    /// <summary>A type by the name that the engine's own calls have for it.</summary>
    private static string NameOf(ReflectType type) => type.Kind == ReflectKind.String ? ApiTypeNames.Text : type.Name is GraphValues.HandleName ? ApiTypeNames.Handle : type.Name;

    private static object DefaultOf(GraphParameter parameter) =>
        parameter.Type.Kind == ReflectKind.String ? Encoding.UTF8.GetString(parameter.Initial) : parameter.Initial.ToArray();

    /// <summary>What a message holds, as a record; null for nothing.</summary>
    private static ApiType? Described(GraphMessage message) => message.Places.Length == 0 ? null : new(message.Name, ApiTypeKind.Record, message.Size, sizeof(ulong))
    {
        Fields = [.. message.Parameters.Select((parameter, index) => new ApiField(parameter.Name, NameOf(parameter.Type), message.Places[index]))],
    };

    /// <summary>A graph's message, heard on a thing.</summary>
    private sealed class Said(Graph graph, GraphMessage message) : ApiEvent(message.Name, null, null)
    {
        public override object Connect(Entity entity, ApiHeard heard)
        {
            var handler = HandlerOf(heard);
            entity.Connect(handler);
            return handler;
        }

        public override void Disconnect(Entity entity, object connection) => entity.Disconnect((MessageHandler<GraphSaying>)connection);

        public override object ConnectLast(Entity entity, ApiHeard heard)
        {
            var handler = HandlerOf(heard);
            entity.World.Messages.ConnectLast(entity.Id, handler);
            return handler;
        }

        public override void DisconnectLast(Entity entity, object connection) => entity.World.Messages.DisconnectLast(entity.Id, (MessageHandler<GraphSaying>)connection);

        // By the message itself, which a graph that was read again has anew: what is on its way from before has other values.
        private MessageHandler<GraphSaying> HandlerOf(ApiHeard heard) => (Entity _, in GraphSaying said) =>
        {
            if (said.Message == message && said.Script.Graph == graph) heard(said.Values);
        };
    }
}
