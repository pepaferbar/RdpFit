using System.ComponentModel;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RdpFit;

/// <summary>A single connection target handed to the session window.</summary>
internal sealed class Profile
{
    public string Id { get; set; } = "";
    public string Group { get; set; } = "";
    public string Name { get; set; } = "";
    public string Server { get; set; } = "";
    public string UserName { get; set; } = "";
    public bool RedirectPrinters { get; set; }
    public bool RedirectClipboard { get; set; } = true;
    public bool RedirectAudio { get; set; }

    public override string ToString()
    {
        var label = string.IsNullOrWhiteSpace(Name) ? Server : Name;
        return string.IsNullOrWhiteSpace(Group) ? label : $"{label} ({Group})";
    }
}

/// <summary>
/// A connection, either inside a group or standalone. Without its own account it uses the group's account and password.
/// </summary>
internal sealed class ServerEntry
{
    public const int DefaultPort = 3389;
    public const int MaxPort = 65535;

    /// <summary>Stable identity; the connection's own password is stored under it.</summary>
    public string Id { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }

    public string Server { get; set; } = "";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Port { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UserName { get; set; }

    public bool RedirectPrinters { get; set; }
    public bool RedirectClipboard { get; set; } = true;
    public bool RedirectAudio { get; set; }

    /// <summary>Added in the dialog and not saved yet; such a connection is neither persisted nor kept when left.</summary>
    [JsonIgnore]
    public bool IsNew { get; set; }

    public static string NewId() => Guid.NewGuid().ToString("N");

    /// <summary>The default port is not stored, so "server" and "server:3389" are the same connection.</summary>
    public static int? NormalizePort(int? port) => port == DefaultPort ? null : port;

    /// <summary>server[:port], as understood by the RDP client.</summary>
    [JsonIgnore]
    public string Address => Port is { } port ? $"{Server}:{port}" : Server;

    [JsonIgnore]
    public string Label
    {
        get
        {
            var address = Address.Length == 0 ? "bez adresy" : Address;
            return string.IsNullOrWhiteSpace(Name) ? address : $"{Name} ({address})";
        }
    }

    [JsonIgnore]
    public bool HasOwnAccount => !string.IsNullOrEmpty(UserName);

    /// <summary>Splits "host:port" into its parts; anything else is returned unchanged.</summary>
    public static (string Host, int? Port) ParseAddress(string text)
    {
        text = text.Trim();
        int colon = text.LastIndexOf(':');
        if (colon > 0 && text.IndexOf(':') == colon &&
            int.TryParse(text[(colon + 1)..], out int port) && port is >= 1 and <= MaxPort)
            return (text[..colon], port);
        return (text, null);
    }

    public string EffectiveUser(ServerGroup? group) => HasOwnAccount ? UserName! : group?.UserName ?? "";

    /// <summary>The connection's own password when it has its own account, otherwise the group's password.</summary>
    public string? FindPassword(ServerGroup? group)
    {
        if (HasOwnAccount)
            return CredentialStore.ReadConnection(Id);
        return group != null && group.UserName.Length > 0 ? CredentialStore.ReadGroup(group.Name) : null;
    }

    public Profile ToProfile(ServerGroup? group) => new()
    {
        Id = Id,
        Group = group?.Name ?? "",
        Name = Name ?? "",
        Server = Address,
        UserName = EffectiveUser(group),
        RedirectPrinters = RedirectPrinters,
        RedirectClipboard = RedirectClipboard,
        RedirectAudio = RedirectAudio,
    };
}

/// <summary>A named group of connections sharing one account. The password lives in Credential Manager.</summary>
internal sealed class ServerGroup
{
    public string Name { get; set; } = "";
    public string UserName { get; set; } = "";
    public List<ServerEntry> Servers { get; set; } = new();
}

/// <summary>Groups with their connections, followed by standalone connections.</summary>
internal sealed class ConnectionTree
{
    public List<ServerGroup> Groups { get; set; } = new();
    public List<ServerEntry> Servers { get; set; } = new();

    /// <summary>Hash of the file content this tree was loaded from; saving fails when the file has changed since.</summary>
    [JsonIgnore]
    public string Stamp { get; set; } = "";

    [JsonIgnore]
    public IEnumerable<ServerEntry> AllServers => Groups.SelectMany(g => g.Servers).Concat(Servers);

    public ServerGroup? GroupOf(ServerEntry server) => Groups.FirstOrDefault(g => g.Servers.Contains(server));

    /// <summary>Finds a connection by its id and reads its stored password.</summary>
    public Profile? Resolve(string id, out string? password)
    {
        password = null;
        var entry = AllServers.FirstOrDefault(s => s.Id == id);
        if (entry == null)
            return null;
        var group = GroupOf(entry);
        password = entry.FindPassword(group);
        return entry.ToProfile(group);
    }
}

/// <summary>The connection list was changed by another RdpFit window since it was loaded.</summary>
internal sealed class ConcurrentChangeException : Exception
{
}

internal static class ProfileStore
{
    private static readonly string DataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RdpFit");

    private static readonly string FilePath = Path.Combine(DataDirectory, "connections.json");
    private static readonly string LegacyFilePath = Path.Combine(DataDirectory, "profiles.json");
    private static readonly string MigratedLegacyFilePath = Path.Combine(DataDirectory, "profiles.migrated.json");

    // Serializes the check-and-write of all RdpFit processes of this user.
    private const string MutexName = @"Local\RdpFit.Connections";

    // A stamp that never matches a file, so a tree that could not be read is never saved over the file.
    private const string UnreadableStamp = "!";

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string? _warning;

    // Profile format of the version before groups.
    private sealed class LegacyProfile
    {
        public string? Name { get; set; }
        public string? Server { get; set; }
        public string? UserName { get; set; }
        public bool RedirectPrinters { get; set; }
        public bool RedirectClipboard { get; set; } = true;
        public bool RedirectAudio { get; set; }
    }

    /// <summary>A problem found while loading that the user should be told about, once.</summary>
    public static string? TakeWarning()
    {
        var warning = _warning;
        _warning = null;
        return warning;
    }

    public static ConnectionTree Load()
    {
        byte[]? bytes;
        string stamp;
        try
        {
            (bytes, stamp) = ReadFile();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _warning = $"Seznam připojení nelze načíst: {e.Message}\nZměny se neuloží, dokud nepůjde soubor přečíst.";
            return new ConnectionTree { Stamp = UnreadableStamp };
        }

        if (bytes == null)
            return File.Exists(LegacyFilePath) ? MigrateLegacy() : new ConnectionTree();

        ConnectionTree? loaded;
        try
        {
            loaded = JsonSerializer.Deserialize<ConnectionTree>(WithoutBom(bytes), Options);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return QuarantineCorrupted();
        }

        var tree = Normalize(loaded, out bool needsSave);
        tree.Stamp = stamp;
        if (needsSave)
            SaveNormalized(tree);
        return tree;
    }

    public static bool HasChanged(ConnectionTree tree)
    {
        try
        {
            return ReadFile().Stamp != tree.Stamp;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <exception cref="ConcurrentChangeException">The file was changed since <paramref name="tree"/> was loaded.</exception>
    public static void Save(ConnectionTree tree)
    {
        if (tree.Stamp == UnreadableStamp)
            throw new IOException("Seznam připojení se nepodařilo načíst, proto ho nelze uložit.");

        // Connections still being created in the dialog are not persisted.
        var clean = new ConnectionTree
        {
            Groups = tree.Groups.Select(g => new ServerGroup
            {
                Name = g.Name,
                UserName = g.UserName,
                Servers = g.Servers.Where(s => !s.IsNew).ToList(),
            }).ToList(),
            Servers = tree.Servers.Where(s => !s.IsNew).ToList(),
        };
        var json = JsonSerializer.SerializeToUtf8Bytes(clean, Options);

        using var mutex = new Mutex(false, MutexName);
        bool owned;
        try
        {
            owned = mutex.WaitOne(TimeSpan.FromSeconds(5));
        }
        catch (AbandonedMutexException)
        {
            owned = true;
        }
        if (!owned)
            throw new IOException("Seznam připojení právě ukládá jiné okno RdpFit.");
        try
        {
            if (ReadFile().Stamp != tree.Stamp)
                throw new ConcurrentChangeException();

            // Written next to the file and swapped in, so a reader never sees a half-written file.
            Directory.CreateDirectory(DataDirectory);
            var temp = FilePath + ".tmp";
            File.WriteAllBytes(temp, json);
            File.Move(temp, FilePath, overwrite: true);
            tree.Stamp = Hash(json);
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static (byte[]? Bytes, string Stamp) ReadFile()
    {
        if (!File.Exists(FilePath))
            return (null, "");
        var bytes = File.ReadAllBytes(FilePath);
        return (bytes, Hash(bytes));
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    private static ReadOnlySpan<byte> WithoutBom(byte[] bytes) =>
        bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }) ? bytes.AsSpan(3) : bytes;

    // A file that cannot be parsed is moved aside instead of being overwritten by the next save.
    private static ConnectionTree QuarantineCorrupted()
    {
        var backup = Path.Combine(DataDirectory, $"connections.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            File.Move(FilePath, backup);
            _warning = $"Seznam připojení byl poškozený a byl odložen jako\n{backup}\nZačíná se s prázdným seznamem.";
            return new ConnectionTree();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _warning = $"Seznam připojení je poškozený:\n{FilePath}\nZměny se neuloží, dokud ho neopravíte nebo nesmažete.";
            return new ConnectionTree { Stamp = UnreadableStamp };
        }
    }

    // Tidies the loaded data without dropping any of it: a group without a unique name is renamed (and the user told).
    private static ConnectionTree Normalize(ConnectionTree? tree, out bool needsSave)
    {
        var result = new ConnectionTree();
        var ids = new HashSet<string>();
        var renamed = new List<string>();
        bool assigned = false;

        void AddServer(List<ServerEntry> target, ServerEntry? server)
        {
            if (server == null)
                return;
            var (host, port) = ServerEntry.ParseAddress((server.Server ?? "").ToLowerInvariant());
            server.Server = host;
            server.Port = ServerEntry.NormalizePort(server.Port ?? port);
            server.Name = string.IsNullOrWhiteSpace(server.Name) ? null : server.Name.Trim();
            server.UserName = string.IsNullOrWhiteSpace(server.UserName) ? null : server.UserName.Trim();
            if (string.IsNullOrEmpty(server.Id) || !ids.Add(server.Id))
            {
                server.Id = ServerEntry.NewId();
                ids.Add(server.Id);
                assigned = true;
            }
            target.Add(server);
        }

        foreach (var g in tree?.Groups ?? new())
        {
            if (g == null)
                continue;
            var original = (g.Name ?? "").Trim();
            var name = original.Length == 0 ? "Skupina bez názvu" : original;
            var unique = name;
            for (int i = 2; result.Groups.Any(x => string.Equals(x.Name, unique, StringComparison.OrdinalIgnoreCase)); i++)
                unique = $"{name} ({i})";
            if (unique != original)
                renamed.Add(original.Length == 0 ? $"(bez názvu) → {unique}" : $"{original} → {unique}");
            g.Name = unique;
            g.UserName = (g.UserName ?? "").Trim();
            var servers = new List<ServerEntry>();
            foreach (var s in g.Servers ?? new())
                AddServer(servers, s);
            g.Servers = servers;
            result.Groups.Add(g);
        }
        foreach (var s in tree?.Servers ?? new())
            AddServer(result.Servers, s);

        if (renamed.Count > 0)
            _warning = "Některé skupiny neměly jedinečný název a byly přejmenovány (heslo skupiny je potřeba zadat znovu):\n" +
                string.Join("\n", renamed);
        needsSave = assigned || renamed.Count > 0;
        return result;
    }

    // Saves what loading had to fix. Connections from before ids existed get their passwords moved first:
    // those were stored per server and account ("RdpFit:TERMSRV/...").
    private static void SaveNormalized(ConnectionTree tree)
    {
        try
        {
            foreach (var group in tree.Groups)
            {
                foreach (var server in group.Servers)
                    MoveLegacyPassword(server, group);
            }
            foreach (var server in tree.Servers)
                MoveLegacyPassword(server, null);
            Save(tree);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ConcurrentChangeException or Win32Exception)
        {
            // Retried on the next load; the old passwords stay until the move has been saved.
            return;
        }
        CredentialStore.DeleteLegacy();
    }

    private static void MoveLegacyPassword(ServerEntry server, ServerGroup? group)
    {
        var user = server.EffectiveUser(group);
        if (user.Length == 0)
            return;
        // The old key used the address as typed, which may have spelled out the default port.
        var password = CredentialStore.ReadLegacy(server.Address, user) ??
            (server.Port == null ? CredentialStore.ReadLegacy($"{server.Server}:{ServerEntry.DefaultPort}", user) : null);
        if (password == null)
            return;
        if (server.HasOwnAccount)
            CredentialStore.WriteConnection(server.Id, user, password);
        else if (group != null && CredentialStore.ReadGroup(group.Name) == null)
            // A connection using the group's account may only use the group's password.
            CredentialStore.WriteGroup(group.Name, user, password);
    }

    // profiles.json of the version before groups: every profile becomes a connection without a group.
    private static ConnectionTree MigrateLegacy()
    {
        List<LegacyProfile>? legacy;
        try
        {
            legacy = JsonSerializer.Deserialize<List<LegacyProfile>>(WithoutBom(File.ReadAllBytes(LegacyFilePath)), Options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            _warning = $"Starý seznam profilů nelze převést:\n{LegacyFilePath}\n{e.Message}";
            return new ConnectionTree();
        }

        var source = new ConnectionTree();
        foreach (var p in legacy ?? new())
        {
            if (p == null)
                continue;
            source.Servers.Add(new ServerEntry
            {
                Name = p.Name,
                Server = p.Server ?? "",
                UserName = p.UserName,
                RedirectPrinters = p.RedirectPrinters,
                RedirectClipboard = p.RedirectClipboard,
                RedirectAudio = p.RedirectAudio,
            });
        }
        var tree = Normalize(source, out _);

        try
        {
            foreach (var server in tree.Servers)
                MoveLegacyPassword(server, null);
            Save(tree);
        }
        catch (ConcurrentChangeException)
        {
            // Another window has just migrated; use its result.
            return Load();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _warning = $"Převedený seznam připojení se nepodařilo uložit: {e.Message}";
            return tree;
        }

        try
        {
            File.Move(LegacyFilePath, MigratedLegacyFilePath, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // connections.json exists now, so the old file is no longer read.
        }
        CredentialStore.DeleteLegacy();
        return tree;
    }
}
