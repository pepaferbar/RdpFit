using System.Runtime.InteropServices;
using System.Text;

namespace RdpFit;

/// <summary>
/// Passwords in Windows Credential Manager as generic credentials: "RdpFit:GROUP/&lt;group&gt;" for a group's account
/// and "RdpFit:CONN/&lt;connection id&gt;" for a connection with its own account.
/// </summary>
internal static class CredentialStore
{
    private const int CRED_TYPE_GENERIC = 1;
    private const int CRED_PERSIST_LOCAL_MACHINE = 2;
    private const string LegacyPrefix = "RdpFit:TERMSRV/";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public int Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public int CredentialBlobSize;
        public IntPtr CredentialBlob;
        public int Persist;
        public int AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, int type, int flags, out IntPtr credential);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref CREDENTIAL credential, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string target, int type, int flags);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredEnumerateW(string? filter, int flags, out int count, out IntPtr credentials);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr buffer);

    private static string GroupTarget(string group) => $"RdpFit:GROUP/{group}";
    private static string ConnectionTarget(string id) => $"RdpFit:CONN/{id}";

    public static string? ReadGroup(string group) => ReadTarget(GroupTarget(group));

    public static void WriteGroup(string group, string user, string password) =>
        WriteTarget(GroupTarget(group), user, password);

    public static void DeleteGroup(string group) => CredDeleteW(GroupTarget(group), CRED_TYPE_GENERIC, 0);

    public static string? ReadConnection(string id) => ReadTarget(ConnectionTarget(id));

    public static void WriteConnection(string id, string user, string password) =>
        WriteTarget(ConnectionTarget(id), user, password);

    public static void DeleteConnection(string id) => CredDeleteW(ConnectionTarget(id), CRED_TYPE_GENERIC, 0);

    /// <summary>Password stored by earlier versions per server and account.</summary>
    public static string? ReadLegacy(string server, string user) => ReadTarget($"{LegacyPrefix}{server}|{user}");

    /// <summary>Removes all passwords stored by earlier versions, once they have been moved.</summary>
    public static void DeleteLegacy()
    {
        if (!CredEnumerateW(LegacyPrefix + "*", 0, out int count, out var list))
            return;
        var targets = new List<string>();
        try
        {
            for (int i = 0; i < count; i++)
            {
                var cred = Marshal.PtrToStructure<CREDENTIAL>(Marshal.ReadIntPtr(list, i * IntPtr.Size));
                if (cred.Type == CRED_TYPE_GENERIC)
                    targets.Add(cred.TargetName);
            }
        }
        finally
        {
            CredFree(list);
        }
        foreach (var target in targets)
            CredDeleteW(target, CRED_TYPE_GENERIC, 0);
    }

    private static string? ReadTarget(string target)
    {
        if (!CredReadW(target, CRED_TYPE_GENERIC, 0, out var ptr))
            return null;
        try
        {
            var cred = Marshal.PtrToStructure<CREDENTIAL>(ptr);
            return cred.CredentialBlobSize == 0
                ? string.Empty
                : Marshal.PtrToStringUni(cred.CredentialBlob, cred.CredentialBlobSize / 2);
        }
        finally
        {
            CredFree(ptr);
        }
    }

    private static void WriteTarget(string target, string user, string password)
    {
        var bytes = Encoding.Unicode.GetBytes(password);
        var blob = Marshal.AllocHGlobal(Math.Max(bytes.Length, 1));
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var cred = new CREDENTIAL
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = target,
                UserName = user,
                CredentialBlob = blob,
                CredentialBlobSize = bytes.Length,
                Persist = CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!CredWriteW(ref cred, 0))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Marshal.FreeHGlobal(blob);
        }
    }
}
