// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;

namespace Fluxion.Animation.Animators;

/// <summary>
/// An <c>.animator</c> file: JSON of an animator controller, flattened into a <see cref="AnimatorController"/> as it is
/// read.
/// <code>
/// { "fluxion_animator": 1, "libraries": [ "uid://..." ],
///   "parameters": [ { "name": "speed", "type": "float" }, { "name": "jump", "type": "trigger" } ],
///   "masks": [ { "name": "upper", "humanoid": [ "spine" ] } ],
///   "layers": [
///     { "name": "Base", "machine": { "default": "Move",
///       "states": [
///         { "name": "Move", "motion": { "tree": "1d", "parameter": "speed",
///             "children": [ { "clip": "idle", "at": 0 }, { "clip": "walk", "at": 1.5 }, { "clip": "run", "at": 4 } ] },
///           "transitions": [ { "to": "Jump", "conditions": [ { "parameter": "jump", "mode": "if" } ], "duration": 0.1 } ] },
///         { "name": "Jump", "motion": "jump", "transitions": [ { "to": "Move", "exit_time": 0.9 } ] } ],
///       "machines": [], "any": [], "entry": [] } },
///     { "name": "Upper", "mask": "upper", "weight": 1, "blending": "override", "machine": { "states": [ { "name": "Wave", "motion": "wave" } ] } } ] }
/// </code>
/// A state's <c>motion</c> is a clip's name, <c>{ "clip", "library" }</c>, or a tree: <c>1d</c> by <c>parameter</c>,
/// <c>simple_directional</c>, <c>freeform_directional</c> or <c>freeform_cartesian</c> by two <c>parameters</c>, or
/// <c>direct</c>, each child by its own <c>parameter</c>. A transition goes <c>to</c> a state or machine by its name,
/// looked for in its own machine, then in those it is in, a path with <c>/</c> going down; or with <c>"exit": true</c>,
/// out of its machine. A sub-machine's own <c>transitions</c> are taken when its exit is.
/// <para>An override controller names its <c>base</c> and the clips it plays in place of the base's:
/// <c>{ "fluxion_animator": 1, "base": "uid://...", "libraries": [...], "overrides": [ { "clip": "walk", "with": "Rig|Walk" } ] }</c>.</para>
/// What makes no sense is passed over and said in the log.
/// </summary>
public static class AnimatorFile
{
    public const string Header = "fluxion_animator";
    public const int Version = 1;
    /// <summary>What a transition takes to blend where its file does not say, in seconds.</summary>
    public const float DefaultDuration = 0.25f;
    /// <summary>How deep machines and trees nest, at most.</summary>
    internal const int DeepestTree = 32;

    private static readonly string[] KindNames = ["float", "int", "bool", "trigger"];
    private static readonly string[] ModeNames = ["if", "if_not", "greater", "less", "equals", "not_equal"];
    private static readonly string[] InterruptionNames = ["none", "current", "next", "current_then_next", "next_then_current"];
    private static readonly string[] BlendNames = ["crossfade", "inertialize"];
    private static readonly string[] TreeNames = ["", "", "1d", "simple_directional", "freeform_directional", "freeform_cartesian", "direct"];
    private static readonly string[] LayerModeNames = ["override", "additive"];

    /// <summary>The controller <paramref name="bytes"/> say; throws <see cref="InvalidDataException"/> for what is no
    /// controller, or one of a newer version.</summary>
    public static AnimatorController Read(ReadOnlySpan<byte> bytes, string source)
    {
        using var document = JsonDocument.Parse(bytes.ToArray(), HandWrittenJson.Document);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(Header, out var version))
            throw new InvalidDataException($"{source} is not an animator controller: \"{Header}\" is missing");
        if (!version.TryGetInt32(out var number)) throw new InvalidDataException($"{source}: \"{Header}\" is not a version number");
        if (number > Version) throw new InvalidDataException($"{source} is of a newer version, {number}, than {Version}");
        return new Builder(source).Build(root);
    }

    public static AnimatorController Read(string text, string source) => Read(Encoding.UTF8.GetBytes(text), source);

    private static JsonElement.ArrayEnumerator Items(JsonElement owner, string key) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(key, out var list) && list.ValueKind == JsonValueKind.Array ? list.EnumerateArray() : default;

    private static string? Text(JsonElement owner, string key) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(key, out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null;

    private static float? Number(JsonElement owner, string key) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(key, out var number) && number.ValueKind == JsonValueKind.Number ? number.GetSingle() : null;

    private static bool Flag(JsonElement owner, string key, bool otherwise) =>
        owner.ValueKind == JsonValueKind.Object && owner.TryGetProperty(key, out var flag) && flag.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? flag.ValueKind == JsonValueKind.True : otherwise;

    /// <summary>The place of <paramref name="text"/> among <paramref name="names"/>, or <paramref name="otherwise"/>.</summary>
    private static int Choice(string? text, string[] names, int otherwise)
    {
        if (text == null) return otherwise;
        var found = Array.IndexOf(names, text);
        return found < 0 ? otherwise : found;
    }

    /// <summary>A machine as it is read, before its transitions are: its place, where it is, and what is in it.</summary>
    private sealed class MachineNode(string name, string path, int index, MachineNode? parent, int layer, JsonElement json)
    {
        public readonly string Name = name;
        public readonly string Path = path;
        public readonly int Index = index;
        public readonly MachineNode? Parent = parent;
        public readonly int Layer = layer;
        public readonly JsonElement Json = json;
        public readonly List<(string Name, int Index, JsonElement Json)> States = [];
        public readonly List<MachineNode> Machines = [];
    }

    /// <summary>A transition as it is read: kept or not once its neighbours' solo and mute are known.</summary>
    private readonly record struct ReadTransition(TransitionDefinition Definition, bool Solo, bool Mute);

    private sealed class Builder(string source)
    {
        private readonly List<string> _libraries = [];
        private readonly List<ParameterDefinition> _parameters = [];
        private readonly List<LayerDefinition> _layers = [];
        private readonly List<MachineNode> _machineNodes = [];
        private readonly List<MachineDefinition> _machines = [];
        private readonly List<StateDefinition> _states = [];
        private readonly List<(MachineNode Machine, JsonElement Json)> _stateNodes = [];
        private readonly List<TransitionDefinition> _transitions = [];
        private readonly List<ConditionDefinition> _conditions = [];
        private readonly List<MotionDefinition> _motions = [];
        private readonly List<ChildDefinition> _children = [];
        private readonly List<ClipReference> _clips = [];
        private readonly Dictionary<ClipReference, int> _clipIndex = [];
        private readonly List<AnimationMask> _masks = [];
        private readonly List<MachineNode?> _layerRoots = [];

        public AnimatorController Build(JsonElement root)
        {
            foreach (var library in Items(root, "libraries"))
                if (library.ValueKind == JsonValueKind.String) _libraries.Add(library.GetString()!);
            foreach (var parameter in Items(root, "parameters")) ReadParameter(parameter);
            foreach (var mask in Items(root, "masks"))
                if (AnimationFile.MaskOf(mask) is { } read) _masks.Add(read);
            var layers = new List<JsonElement>();
            foreach (var layer in Items(root, "layers")) layers.Add(layer);
            // First every machine and state, so a transition finds any of them; then what each holds.
            for (var at = 0; at < layers.Count; at++) PlaceLayer(layers[at], at);
            foreach (var node in _machineNodes) FinishMachine(node);
            for (var at = 0; at < _states.Count; at++) FinishState(at);
            for (var at = 0; at < layers.Count; at++) FinishSyncedLayer(layers[at], at);
            var overrides = new List<ClipOverride>();
            foreach (var given in Items(root, "overrides"))
            {
                if (Text(given, "clip") is not { } original || Text(given, "with") is not { } with) continue;
                overrides.Add(new ClipOverride(original, new ClipReference((int)(Number(given, "library") ?? -1), with)));
            }
            var name = Text(root, "name") ?? System.IO.Path.GetFileNameWithoutExtension(source);
            return new AnimatorController(source, name, [.. _libraries], [.. _parameters], [.. _layers], [.. _machines], [.. _states],
                [.. _transitions], [.. _conditions], [.. _motions], [.. _children], [.. _clips], [.. _masks], Text(root, "base"), [.. overrides]);
        }

        private void ReadParameter(JsonElement given)
        {
            if (Text(given, "name") is not { } name) return;
            var kind = (AnimatorParameterKind)Choice(Text(given, "type"), KindNames, 0);
            var value = 0f;
            if (given.TryGetProperty("default", out var held))
                value = held.ValueKind switch { JsonValueKind.True => 1, JsonValueKind.Number => held.GetSingle(), _ => 0 };
            if (kind == AnimatorParameterKind.Int) value = MathF.Round(value);
            if (kind is AnimatorParameterKind.Bool or AnimatorParameterKind.Trigger) value = value != 0 ? 1 : 0;
            _parameters.Add(new ParameterDefinition(name, kind, value));
        }

        private int ParameterNamed(string? name, string what)
        {
            if (name == null) return -1;
            var found = _parameters.FindIndex(parameter => parameter.Name == name);
            if (found < 0) Log.Warning($"{source}: Parameter '{name}', used by {what}, does not exist.");
            return found;
        }

        /// <summary>A layer's place, and its machines' and states' places, all but what they hold.</summary>
        private void PlaceLayer(JsonElement given, int index)
        {
            var name = Text(given, "name") ?? (index == 0 ? "Base" : "Layer " + index);
            var synced = Text(given, "synced");
            var syncedTo = synced == null ? -1 : _layers.FindIndex(layer => layer.Name == synced);
            if (synced != null && (syncedTo < 0 || _layers[syncedTo].SyncedTo >= 0))
            {
                Log.Warning($"{source}: Layer '{name}' is synced to '{synced}', which is not an earlier layer with state machines of its own.");
                syncedTo = -1;
            }
            var machine = -1;
            if (syncedTo >= 0)
            {
                machine = _layers[syncedTo].Machine;
                _layerRoots.Add(null);
            }
            else
            {
                given.TryGetProperty("machine", out var machineJson);
                var node = PlaceMachine(name, "", machineJson, null, index, 0);
                machine = node.Index;
                _layerRoots.Add(node);
            }
            _layers.Add(new LayerDefinition(name, index == 0 ? 1 : Math.Clamp(Number(given, "weight") ?? 1, 0, 1), Text(given, "mask") ?? "",
                (LayerMode)Choice(Text(given, "blending"), LayerModeNames, 0), Flag(given, "ik", false), syncedTo, machine, null));
        }

        private MachineNode PlaceMachine(string name, string path, JsonElement given, MachineNode? parent, int layer, int depth)
        {
            var node = new MachineNode(name, path, _machineNodes.Count, parent, layer, given);
            _machineNodes.Add(node);
            _machines.Add(default);
            parent?.Machines.Add(node);
            foreach (var state in Items(given, "states"))
            {
                if (Text(state, "name") is not { } stateName) continue;
                var statePath = path + stateName;
                node.States.Add((stateName, _states.Count, state));
                _states.Add(new StateDefinition(stateName, statePath, 0, node.Index, layer, -1, 1, -1, 0, -1, false, -1, -1, 0, default, []));
                _stateNodes.Add((node, state));
            }
            if (depth >= DeepestTree)
            {
                Log.Warning($"{source}: State machines in '{path}' are nested deeper than {DeepestTree} levels. The deeper ones are ignored.");
                return node;
            }
            foreach (var machine in Items(given, "machines"))
            {
                if (Text(machine, "name") is not { } machineName) continue;
                PlaceMachine(machineName, path + machineName + "/", machine, node, layer, depth + 1);
            }
            return node;
        }

        private string LayerNameOf(int layer) => _layers.Count > layer ? _layers[layer].Name : "";

        /// <summary>A machine's default, entry and Any State transitions, and the transitions out of its node.</summary>
        private void FinishMachine(MachineNode node)
        {
            var given = node.Json;
            var defaultName = Text(given, "default");
            NodeRef start;
            if (defaultName != null && Find(node, defaultName, downOnly: true) is { } found) start = found;
            else
            {
                if (defaultName != null) Log.Warning($"{source}: State machine '{LayerNameOf(node.Layer)}/{node.Path}' has no default state '{defaultName}'. The first state is used.");
                start = node.States.Count > 0 ? new NodeRef(NodeKind.State, node.States[0].Index)
                    : node.Machines.Count > 0 ? new NodeRef(NodeKind.Machine, node.Machines[0].Index) : new NodeRef(NodeKind.State, -1);
            }
            var entry = Transitions(Items(given, "entry"), node, alwaysAllowed: true);
            var any = Transitions(Items(given, "any"), node, alwaysAllowed: false);
            // A machine's own transitions are in the machine it is in.
            var exits = node.Parent == null ? default : Transitions(Items(given, "transitions"), node.Parent, alwaysAllowed: true);
            _machines[node.Index] = new MachineDefinition(node.Name, node.Path, node.Parent?.Index ?? -1, node.Layer, start, entry, any, exits);
        }

        private void FinishState(int index)
        {
            var (machine, given) = _stateNodes[index];
            var held = _states[index];
            var layerName = LayerNameOf(held.Layer);
            var what = $"state '{layerName}/{held.Path}'";
            var motion = given.TryGetProperty("motion", out var motionJson) ? Motion(motionJson, what, 0) : -1;
            var behaviours = new List<string>();
            foreach (var behaviour in Items(given, "behaviours"))
                if (behaviour.ValueKind == JsonValueKind.String) behaviours.Add(behaviour.GetString()!);
            var tag = Text(given, "tag");
            _states[index] = held with
            {
                Hash = AnimatorHash.Of(layerName + "/" + held.Path),
                Motion = motion,
                Speed = Number(given, "speed") ?? 1,
                SpeedParameter = ParameterNamed(Text(given, "speed_parameter"), what),
                CycleOffset = Number(given, "cycle_offset") ?? 0,
                CycleOffsetParameter = ParameterNamed(Text(given, "cycle_offset_parameter"), what),
                Mirror = Flag(given, "mirror", false),
                MirrorParameter = ParameterNamed(Text(given, "mirror_parameter"), what),
                TimeParameter = ParameterNamed(Text(given, "time_parameter"), what),
                Tag = tag == null ? 0 : AnimatorHash.Of(tag),
                Transitions = Transitions(Items(given, "transitions"), machine, alwaysAllowed: false),
                Behaviours = [.. behaviours],
            };
        }

        /// <summary>A synced layer's own motion for each state of the layer it is synced to, by the state's path.</summary>
        private void FinishSyncedLayer(JsonElement given, int index)
        {
            var layer = _layers[index];
            if (layer.SyncedTo < 0) return;
            var motions = new int[_states.Count];
            Array.Fill(motions, -1);
            if (given.TryGetProperty("motions", out var listed) && listed.ValueKind == JsonValueKind.Object)
            {
                foreach (var pair in listed.EnumerateObject())
                {
                    var root = _layerRoots[layer.SyncedTo]!;
                    if (Find(root, pair.Name, downOnly: true) is not { Kind: NodeKind.State } state)
                    {
                        Log.Warning($"{source}: Synced layer '{layer.Name}' sets a motion for state '{pair.Name}', which layer '{_layers[layer.SyncedTo].Name}' does not have.");
                        continue;
                    }
                    motions[state.Index] = Motion(pair.Value, $"state '{pair.Name}' of synced layer '{layer.Name}'", 0);
                }
            }
            _layers[index] = layer with { SyncedMotions = motions };
        }

        /// <summary>The state or machine a name or path names from <paramref name="from"/>: its first part in the machine
        /// or, unless <paramref name="downOnly"/>, in one it is in; the rest down from there.</summary>
        private NodeRef? Find(MachineNode from, string path, bool downOnly)
        {
            var parts = path.Split('/');
            for (var context = from; context != null; context = downOnly ? null : context.Parent)
            {
                var found = Down(context, parts);
                if (found != null) return found;
            }
            return null;
        }

        private static NodeRef? Down(MachineNode context, string[] parts)
        {
            var machine = context;
            for (var at = 0; at < parts.Length; at++)
            {
                var last = at == parts.Length - 1;
                if (last)
                    foreach (var state in machine.States)
                        if (state.Name == parts[at]) return new NodeRef(NodeKind.State, state.Index);
                var next = machine.Machines.Find(held => held.Name == parts[at]);
                if (next == null) return null;
                if (last) return new NodeRef(NodeKind.Machine, next.Index);
                machine = next;
            }
            return null;
        }

        /// <summary>A run of transitions read from <paramref name="items"/>, each found from <paramref name="context"/>:
        /// muted ones left out and, where one is solo, all but the solo ones. One with no condition and no exit time is
        /// never taken, unless <paramref name="alwaysAllowed"/>, as an entry's is.</summary>
        private IndexRange Transitions(JsonElement.ArrayEnumerator items, MachineNode context, bool alwaysAllowed)
        {
            var read = new List<ReadTransition>();
            foreach (var given in items)
                if (Transition(given, context, alwaysAllowed) is { } transition) read.Add(transition);
            var solo = read.Exists(transition => transition.Solo);
            var first = _transitions.Count;
            foreach (var transition in read)
                if (!transition.Mute && (!solo || transition.Solo)) _transitions.Add(transition.Definition);
            return new IndexRange(first, _transitions.Count - first);
        }

        private ReadTransition? Transition(JsonElement given, MachineNode context, bool alwaysAllowed)
        {
            var where = $"{LayerNameOf(context.Layer)}/{context.Path}";
            NodeRef to;
            if (Flag(given, "exit", false)) to = new NodeRef(NodeKind.Exit, context.Index);
            else if (Text(given, "to") is { } name && Find(context, name, downOnly: false) is { } found) to = found;
            else
            {
                Log.Warning($"{source}: Transition in '{where}' has no valid target ('{Text(given, "to")}'). The transition is ignored.");
                return null;
            }
            var first = _conditions.Count;
            foreach (var condition in Items(given, "conditions"))
            {
                var parameter = ParameterNamed(Text(condition, "parameter"), $"a condition in '{where}'");
                if (parameter < 0) continue;
                var kind = _parameters[parameter].Kind;
                var flagLike = kind is AnimatorParameterKind.Bool or AnimatorParameterKind.Trigger;
                var mode = (ConditionMode)Choice(Text(condition, "mode"), ModeNames, flagLike ? (int)ConditionMode.If : (int)ConditionMode.Greater);
                if (flagLike != mode is ConditionMode.If or ConditionMode.IfNot || (kind == AnimatorParameterKind.Float && mode is ConditionMode.Equals or ConditionMode.NotEqual))
                {
                    Log.Warning($"{source}: Condition '{ModeNames[(int)mode]}' in '{where}' cannot be used with the {KindNames[(int)kind]} parameter '{_parameters[parameter].Name}'. The condition is ignored.");
                    continue;
                }
                _conditions.Add(new ConditionDefinition(parameter, mode, Number(condition, "value") ?? 0));
            }
            var conditions = new IndexRange(first, _conditions.Count - first);
            var exitTime = Number(given, "exit_time");
            if (!alwaysAllowed && exitTime == null && conditions.Count == 0)
            {
                Log.Warning($"{source}: Transition in '{where}' has no condition and no exit time. The transition is ignored.");
                return null;
            }
            var definition = new TransitionDefinition(to, conditions, exitTime != null, exitTime ?? 0,
                MathF.Max(Number(given, "duration") ?? (alwaysAllowed ? 0 : DefaultDuration), 0), Flag(given, "fixed_duration", true),
                Number(given, "offset") ?? 0, (InterruptionSource)Choice(Text(given, "interruption"), InterruptionNames, 0),
                Flag(given, "ordered_interruption", true), Flag(given, "can_transition_to_self", true),
                (TransitionBlend)Choice(Text(given, "blend"), BlendNames, 0));
            return new ReadTransition(definition, Flag(given, "solo", false), Flag(given, "mute", false));
        }

        /// <summary>A motion's place, read with every motion under it: a clip by its name or <c>{ "clip" }</c>, or a
        /// tree.</summary>
        private int Motion(JsonElement given, string what, int depth)
        {
            if (given.ValueKind == JsonValueKind.String) return ClipMotion(new ClipReference(-1, given.GetString()!));
            if (given.ValueKind != JsonValueKind.Object) return -1;
            if (Text(given, "clip") is { } clip) return ClipMotion(new ClipReference((int)(Number(given, "library") ?? -1), clip));
            if (given.TryGetProperty("motion", out var inner)) return Motion(inner, what, depth);
            var kind = (MotionKind)Choice(Text(given, "tree"), TreeNames, 0);
            if (kind is MotionKind.None or MotionKind.Clip)
            {
                Log.Warning($"{source}: The motion of {what} is neither a clip nor a known blend tree. The motion is ignored.");
                return -1;
            }
            if (depth >= DeepestTree)
            {
                Log.Warning($"{source}: Blend trees in {what} are nested deeper than {DeepestTree} levels. The deeper ones are ignored.");
                return -1;
            }
            var parameterX = -1;
            var parameterY = -1;
            if (kind == MotionKind.Blend1D) parameterX = ParameterNamed(Text(given, "parameter"), what);
            else if (kind != MotionKind.Direct)
            {
                var names = new List<string>();
                foreach (var name in Items(given, "parameters"))
                    if (name.ValueKind == JsonValueKind.String) names.Add(name.GetString()!);
                parameterX = ParameterNamed(names.Count > 0 ? names[0] : null, what);
                parameterY = ParameterNamed(names.Count > 1 ? names[1] : null, what);
            }
            var children = new List<ChildDefinition>();
            foreach (var child in Items(given, "children"))
            {
                var motion = Motion(child, what, depth + 1);
                if (motion < 0) continue;
                var position = Vector2.Zero;
                var threshold = 0f;
                if (child.TryGetProperty("at", out var at))
                {
                    if (at.ValueKind == JsonValueKind.Number) threshold = position.X = at.GetSingle();
                    else if (at.ValueKind == JsonValueKind.Array)
                    {
                        var part = 0;
                        foreach (var number in at.EnumerateArray())
                        {
                            if (part == 2) break;
                            position[part++] = number.ValueKind == JsonValueKind.Number ? number.GetSingle() : 0;
                        }
                        threshold = position.X;
                    }
                }
                var direct = kind == MotionKind.Direct ? ParameterNamed(Text(child, "parameter"), what) : -1;
                children.Add(new ChildDefinition(motion, threshold, position, direct, Number(child, "time_scale") is { } scale && scale > 0 ? scale : 1,
                    Flag(child, "mirror", false), Number(child, "cycle_offset") ?? 0));
            }
            // Along one parameter, in the order of their thresholds.
            if (kind == MotionKind.Blend1D) children.Sort((first, second) => first.Threshold.CompareTo(second.Threshold));
            var firstChild = _children.Count;
            _children.AddRange(children);
            _motions.Add(new MotionDefinition(kind, -1, parameterX, parameterY, new IndexRange(firstChild, children.Count)));
            return _motions.Count - 1;
        }

        private int ClipMotion(ClipReference reference)
        {
            if (!_clipIndex.TryGetValue(reference, out var clip))
            {
                clip = _clips.Count;
                _clips.Add(reference);
                _clipIndex[reference] = clip;
            }
            _motions.Add(new MotionDefinition(MotionKind.Clip, clip, -1, -1, default));
            return _motions.Count - 1;
        }
    }
}
