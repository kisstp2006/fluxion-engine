// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Plugins.XRBody;

/// <summary>Who the player is in a headset, kept in one file of their own for every game: which avatar they wear and how
/// tall they are.</summary>
public sealed class PlayerProfile
{
    private const string FolderName = "Fluxion", FileName = "vr-player.json", AvatarField = "avatar", EyeHeightField = "eye_height";

    private readonly string _file;

    private PlayerProfile(string file) => _file = file;

    /// <summary>The system's folder for programs' data, where every game looks.</summary>
    public static string DefaultFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);

    /// <summary>The player's own <c>.vrm</c> file; empty for none.</summary>
    public string Avatar { get; set; } = "";

    /// <summary>How high the player's eyes are over the floor as they stand, in metres; nought until it is measured.</summary>
    public float EyeHeight { get; set; }

    /// <summary>The profile in <paramref name="folder"/>; an empty one where there is none or it cannot be read.</summary>
    public static PlayerProfile Read(string folder)
    {
        var profile = new PlayerProfile(Path.Combine(folder, FileName));
        if (!File.Exists(profile._file)) return profile;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllBytes(profile._file));
            if (json.RootElement.TryGetProperty(AvatarField, out var avatar)) profile.Avatar = avatar.GetString() ?? "";
            if (json.RootElement.TryGetProperty(EyeHeightField, out var height)) profile.EyeHeight = height.GetSingle();
        }
        catch (Exception unreadable) when (unreadable is JsonException or IOException or InvalidOperationException or FormatException)
        {
            Log.Warning($"{profile._file} could not be read: {unreadable.Message}");
        }
        return profile;
    }

    /// <summary>Keeps it for the next game.</summary>
    public void Write()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            using var file = File.Create(_file);
            using var json = new Utf8JsonWriter(file, new JsonWriterOptions { Indented = true });
            json.WriteStartObject();
            json.WriteString(AvatarField, Avatar);
            json.WriteNumber(EyeHeightField, EyeHeight);
            json.WriteEndObject();
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            Log.Warning($"{_file} could not be written: {refused.Message}");
        }
    }
}
