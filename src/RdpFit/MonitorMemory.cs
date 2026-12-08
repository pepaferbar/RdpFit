using System.Runtime.InteropServices;
using System.Text.Json;

namespace RdpFit;

/// <summary>
/// Remembers which monitor the window was on, separately for every combination of connected monitors
/// (laptop only, docking station A, docking station B, ...). Monitors are identified by their hardware
/// interface name rather than by position or "\\.\DISPLAYn", which change between docking setups.
/// </summary>
internal static class MonitorMemory
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RdpFit", "monitors.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Returns the monitor used last time with the current set of monitors, or null if unknown / not connected.</summary>
    public static Screen? Recall()
    {
        var map = Load();
        if (!map.TryGetValue(LayoutKey(), out var id))
            return null;
        return Screen.AllScreens.FirstOrDefault(s => Id(s) == id);
    }

    public static void Remember(Screen screen)
    {
        var map = Load();
        map[LayoutKey()] = Id(screen);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(map, Options));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static string LayoutKey() =>
        string.Join("|", Screen.AllScreens.Select(Id).OrderBy(i => i, StringComparer.Ordinal));

    private static string Id(Screen screen)
    {
        var device = new Native.DISPLAY_DEVICE { cb = Marshal.SizeOf<Native.DISPLAY_DEVICE>() };
        if (Native.EnumDisplayDevices(screen.DeviceName, 0, ref device, Native.EDD_GET_DEVICE_INTERFACE_NAME)
            && device.DeviceID.Length > 0)
            return device.DeviceID;
        return screen.DeviceName;
    }

    private static Dictionary<string, string> Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception)
        {
            return new();
        }
    }
}
