using System;
using System.IO;
using System.Text.Json;

internal enum Appearance { System, Light, Dark }

internal sealed record DesktopSettings(Appearance Theme = Appearance.System, bool Animation = true)
{
    public static DesktopSettings Read(string folder)
    {
        try
        {
            var value = JsonSerializer.Deserialize<DesktopSettings>(File.ReadAllBytes(Path.Combine(folder, "desktop.json")));
            if (value != null && Enum.IsDefined(value.Theme)) return value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Write(string folder)
    {
        string path = Path.Combine(folder, "desktop.json");
        File.WriteAllBytes(path + ".new", JsonSerializer.SerializeToUtf8Bytes(this));
        File.Move(path + ".new", path, true);
    }
}
