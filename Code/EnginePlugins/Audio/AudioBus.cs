// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Fluxion.Audio;
using Fluxion.Core.Configuration;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Project;

namespace Fluxion.Plugins.Audio;

/// <summary>The sound a project has. Its buses are there before the first scene, whose sounds name them.
/// <code>
/// "audio": { "buses": [{ "name": "Music", "volume_db": -6 }, { "name": "Menu", "output": "Music" }] }
/// </code></summary>
[ProjectSettings("audio", Label = "Audio")]
public sealed class AudioSettings
{
    /// <summary>One called <c>Master</c> says how loud the master is.</summary>
    public AudioBusDefinition[] Buses = [];
}

/// <summary>A bus as the project file has it.</summary>
/// <param name="Output">The bus it is mixed into.</param>
public sealed record AudioBusDefinition(string Name, float VolumeDb = 0, bool Muted = false, string Output = Sounds.MasterName) : ISettingValue<AudioBusDefinition>
{
    static bool ISettingValue<AudioBusDefinition>.TryReadSetting(JsonElement value, [NotNullWhen(true)] out AudioBusDefinition? read)
    {
        read = null;
        if (value.ValueKind != JsonValueKind.Object) return false;
        var bus = new AudioBusDefinition("");
        foreach (var field in value.EnumerateObject())
            switch (field.Name)
            {
                case "name" when field.Value.ValueKind == JsonValueKind.String: bus = bus with { Name = field.Value.GetString()! }; break;
                case "output" when field.Value.ValueKind == JsonValueKind.String: bus = bus with { Output = field.Value.GetString()! }; break;
                case "volume_db" when field.Value.ValueKind == JsonValueKind.Number: bus = bus with { VolumeDb = field.Value.GetSingle() }; break;
                case "muted" when field.Value.ValueKind is JsonValueKind.True or JsonValueKind.False: bus = bus with { Muted = field.Value.GetBoolean() }; break;
                default: return false;
            }
        if (bus.Name.Length == 0) return false;
        read = bus;
        return true;
    }

    static void ISettingValue<AudioBusDefinition>.WriteSetting(Utf8JsonWriter writer, AudioBusDefinition value)
    {
        writer.WriteStartObject();
        writer.WriteString("name", value.Name);
        if (value.VolumeDb != 0) writer.WriteNumber("volume_db", value.VolumeDb);
        if (value.Muted) writer.WriteBoolean("muted", true);
        if (value.Output != Sounds.MasterName) writer.WriteString("output", value.Output);
        writer.WriteEndObject();
    }
}

/// <summary>A bus sounds are mixed on, and how loud all of it is: what the game makes it, <see cref="VolumeDb"/> and
/// <see cref="Muted"/>, times what the player chose, <see cref="PlayerVolume"/> and <see cref="PlayerMuted"/>. A game that fades
/// its music never touches the player's choice, which is kept with the other settings as <c>audio.volume.music</c> and
/// <c>audio.muted.music</c>.
/// <code>
/// slider.Value = sounds.Buses["Music"].PlayerVolume;   // 0 to 1, in the menu
/// sounds.Buses["Music"].VolumeDb = -12;                // quieter while somebody speaks
/// </code></summary>
public sealed class AudioBus
{
    private readonly Device _device;
    private float _volumeDb;
    private bool _muted;
    private readonly FloatCVar _playerVolume;
    private readonly BoolCVar _playerMuted;
    /// <summary>The settings this bus made, rather than found there.</summary>
    private readonly List<CVar> _made = [];

    internal AudioBus(Device device, AudioBusId id, string name, Submix submix, float volumeDb)
    {
        (_device, Id, Name, Submix, _volumeDb) = (device, id, name, submix, volumeDb);
        var setting = name.ToLowerInvariant().Replace(' ', '_');
        _playerVolume = Setting($"audio.volume.{setting}", named => new FloatCVar(named, 1, $"The player's volume of {name}.", CVarFlags.Save, 0, 1));
        _playerMuted = Setting($"audio.muted.{setting}", named => new BoolCVar(named, false, $"Whether the player silenced {name}.", CVarFlags.Save));
        _playerVolume.Changed += PlayerChose;
        _playerMuted.Changed += PlayerChose;
        Apply();
    }

    /// <summary>What a component holds it by.</summary>
    public AudioBusId Id { get; }
    public string Name { get; }
    internal Submix Submix { get; }

    /// <summary>The setting of that name: made, or that of another device's bus.</summary>
    private TSetting Setting<TSetting>(string name, Func<string, TSetting> make) where TSetting : CVar
    {
        if (CVars.Find(name) is TSetting there) return there;
        var made = make(name);
        _made.Add(made);
        return made;
    }

    private void PlayerChose(CVar setting) => Apply();

    /// <summary>The settings let go of; what the player chose stays for the next of their names.</summary>
    internal void Release()
    {
        _playerVolume.Changed -= PlayerChose;
        _playerMuted.Changed -= PlayerChose;
        foreach (var setting in _made) CVars.Unregister(setting);
    }

    /// <summary>How loud the player wants it, from 0, silent, to 1, as the game has it: what a slider shows, even to the
    /// ear.</summary>
    public float PlayerVolume
    {
        get => _playerVolume.Value;
        set => _playerVolume.Value = value;
    }

    /// <summary>Silenced by the player, with the volume kept.</summary>
    public bool PlayerMuted
    {
        get => _playerMuted.Value;
        set => _playerMuted.Value = value;
    }

    /// <summary>0 is as loud as it is; -6 about half as loud.</summary>
    public float VolumeDb
    {
        get => _volumeDb;
        set
        {
            _volumeDb = value;
            Apply();
        }
    }

    /// <summary>Silent, with its volume kept.</summary>
    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            Apply();
        }
    }

    // Hearing goes by the ratio of two sounds: squared, the middle of a slider sounds about half as loud.
    internal float Gain => Muted || PlayerMuted ? 0 : Sounds.Linear(VolumeDb) * PlayerVolume * PlayerVolume;

    /// <summary>The master's own volume is every voice's: it is held as the voices' gain instead.</summary>
    private void Apply()
    {
        if (Id != AudioBusId.Master) _device.SetVolume(Submix, Gain);
    }

    public static implicit operator AudioBusId(AudioBus bus) => bus.Id;
}

/// <summary>The buses sounds are mixed on: the master, which is always there, those of the project's
/// <see cref="AudioSettings"/>, and those the game adds.
/// <code>
/// sounds.Buses["Music"].VolumeDb = -6;
/// player.Bus = sounds.Buses["Music"];
/// </code></summary>
public sealed class AudioBuses : IReadOnlyCollection<AudioBus>
{
    private readonly Device _device;
    private readonly List<AudioBus> _buses = [];

    internal AudioBuses(Device device, IReadOnlyList<AudioBusDefinition> project)
    {
        _device = device;
        _buses.Add(new AudioBus(device, AudioBusId.Master, Sounds.MasterName, Submix.Master, 0));
        var waiting = project.ToList();
        // One that is mixed into another comes after it, whatever their order in the file.
        while (waiting.Count > 0)
        {
            var next = waiting.FindIndex(bus => bus.Name == Sounds.MasterName || TryGet(bus.Output, out _));
            var definition = waiting[Math.Max(next, 0)];
            waiting.Remove(definition);
            if (next < 0) Log.Warning($"Output '{definition.Output}' of audio bus '{definition.Name}' does not exist or leads back to the same bus. The master bus is used.");
            var bus = definition.Name == Sounds.MasterName ? Master : Add(definition.Name, output: next < 0 ? Master : this[definition.Output]);
            (bus.VolumeDb, bus.Muted) = (definition.VolumeDb, definition.Muted);
        }
    }

    public AudioBus Master => _buses[0];
    public int Count => _buses.Count;

    /// <summary>The bus called <paramref name="name"/>; throws where there is none.</summary>
    public AudioBus this[string name] => TryGet(name, out var bus) ? bus : throw new KeyNotFoundException($"no bus is called \"{name}\"");

    public AudioBus this[AudioBusId bus] => _buses[bus.Index];

    public bool TryGet(string name, [NotNullWhen(true)] out AudioBus? bus)
    {
        bus = _buses.Find(candidate => candidate.Name == name);
        return bus is not null;
    }

    /// <summary>A bus mixed into <paramref name="output"/>, the master when none is given.</summary>
    public AudioBus Add(string name, float volumeDb = 0, AudioBus? output = null)
    {
        if (_buses.Count > byte.MaxValue) throw new InvalidOperationException("there are as many buses as there can be");
        var made = new AudioBus(_device, new AudioBusId((byte)_buses.Count), name, _device.CreateSubmix(Sounds.Linear(volumeDb), (output ?? Master).Submix), volumeDb);
        _buses.Add(made);
        return made;
    }

    internal void Release()
    {
        foreach (var bus in _buses) bus.Release();
    }

    public IEnumerator<AudioBus> GetEnumerator() => _buses.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
