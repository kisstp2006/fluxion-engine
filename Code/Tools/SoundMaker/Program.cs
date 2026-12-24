// SPDX-License-Identifier: MIT OR Apache-2.0
// Makes the sounds of the starter "room" from noise, ringing and falling tones alone, so that nobody else has a right to them:
//   dotnet run --project Code/Tools/SoundMaker -- Code/Tools/ProjectTool/Templates/room/Assets/Sounds
using Fluxion.SoundMaker;

const int BadArguments = 2;
if (args is not [var folder])
{
    Console.Error.WriteLine("Give the folder the sounds are written into.");
    return BadArguments;
}
Directory.CreateDirectory(folder);
foreach (var (name, sound) in RoomSounds.All())
{
    var path = Path.Combine(folder, name + ".wav");
    File.WriteAllBytes(path, sound.ToWav());
    Console.WriteLine($"{path}, {sound.Seconds:0.00} s");
}
return 0;
