using System.Text.Json;

namespace RdpFit;

/// <summary>
/// Which groups the user has collapsed in the connection tree. Kept apart from connections.json so that folding a
/// group never rewrites the connection list. Groups are expanded unless listed.
/// </summary>
internal static class TreeStateStore
{
    private sealed class State
    {
        public List<string> Collapsed { get; set; } = new();
    }

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RdpFit", "tree-state.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static HashSet<string> LoadCollapsed()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var state = JsonSerializer.Deserialize<State>(File.ReadAllText(FilePath));
                return new HashSet<string>(state?.Collapsed ?? new(), StringComparer.OrdinalIgnoreCase);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
        }
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    // Only a convenience: failing to remember the folding must not disturb the user.
    public static void SaveCollapsed(IEnumerable<string> collapsed)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var json = JsonSerializer.Serialize(new State { Collapsed = collapsed.OrderBy(n => n).ToList() }, Options);
            File.WriteAllText(FilePath, json);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
