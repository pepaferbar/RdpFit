using System.Text.Json;

namespace RdpFit;

internal sealed class Profile
{
    public string Name { get; set; } = "";
    public string Server { get; set; } = "";
    public string UserName { get; set; } = "";
    public bool RedirectPrinters { get; set; }
    public bool RedirectClipboard { get; set; } = true;
    public bool RedirectAudio { get; set; }

    public override string ToString() =>
        string.IsNullOrWhiteSpace(Name) ? $"{UserName}@{Server}" : Name;
}

internal static class ProfileStore
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RdpFit", "profiles.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<Profile> Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<List<Profile>>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception)
        {
            return new();
        }
    }

    public static void Save(List<Profile> profiles)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(profiles, Options));
    }
}
