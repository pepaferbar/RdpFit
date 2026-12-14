using System.Runtime.InteropServices;
using System.Text;

namespace RdpFit;

/// <summary>
/// Taskbar Jump List, written through the shell's ICustomDestinationList: one category per group in tree order, then
/// the connections without a group. Items in categories can be pinned; each one relaunches RdpFit with --connect.
/// </summary>
internal static class JumpListManager
{
    public const string ConnectSwitch = "--connect";
    private const string NoGroupCategory = "Bez skupiny";

    private const int E_ACCESSDENIED = unchecked((int)0x80070005);

    private static readonly Guid CLSID_DestinationList = new("77F10CF0-3DB5-4966-B520-B7C54FD35ED6");
    private static readonly Guid CLSID_EnumerableObjectCollection = new("2D3468C1-36A7-43B6-AC24-D3F02FD9607A");
    private static readonly Guid CLSID_ShellLink = new("00021401-0000-0000-C000-000000000046");

    // PKEY_Title: the text shown for a link in the Jump List.
    private static readonly PROPERTYKEY PKEY_Title = new() { fmtid = new Guid("F29F85E0-4FF9-1068-AB91-08002B27B3D9"), pid = 2 };

    public static void Update(ConnectionTree tree)
    {
        // The jump list is a convenience; it must never break the application.
        try
        {
            if (Environment.ProcessPath is { } exe)
                Apply(tree, exe);
        }
        catch (Exception)
        {
        }
    }

    private static void Apply(ConnectionTree tree, string exe)
    {
        var list = Create<ICustomDestinationList>(CLSID_DestinationList);
        var arrayId = typeof(IObjectArray).GUID;
        Marshal.ThrowExceptionForHR(list.BeginList(out _, ref arrayId, out var removedObject));
        try
        {
            // Entries the user removed from the list must not be added again (the shell rejects the whole category).
            var removed = RemovedIds((IObjectArray)removedObject);
            var categories = tree.Groups.Select(g => (g.Name, g.Servers)).Append((NoGroupCategory, tree.Servers));
            var tasks = Create<IObjectCollection>(CLSID_EnumerableObjectCollection);
            int taskCount = 0;
            foreach (var (name, servers) in categories)
            {
                var items = Create<IObjectCollection>(CLSID_EnumerableObjectCollection);
                var links = servers.Where(s => !s.IsNew && s.Address.Length > 0 && !removed.Contains(s.Id)).Select(s => CreateLink(exe, s)).ToList();
                if (links.Count == 0)
                    continue;
                foreach (var link in links)
                    items.AddObject(link);
                int hr = list.AppendCategory(name, (IObjectArray)items);
                // Custom categories are refused when Windows is set not to show recent items; tasks still work.
                if (hr == E_ACCESSDENIED)
                {
                    foreach (var link in links)
                        tasks.AddObject(link);
                    taskCount += links.Count;
                }
                else
                {
                    Marshal.ThrowExceptionForHR(hr);
                }
            }
            if (taskCount > 0)
                Marshal.ThrowExceptionForHR(list.AddUserTasks((IObjectArray)tasks));
            Marshal.ThrowExceptionForHR(list.CommitList());
        }
        catch
        {
            list.AbortList();
            throw;
        }
    }

    private static HashSet<string> RemovedIds(IObjectArray removed)
    {
        var ids = new HashSet<string>();
        var linkId = typeof(IShellLinkW).GUID;
        removed.GetCount(out uint count);
        for (uint i = 0; i < count; i++)
        {
            removed.GetAt(i, ref linkId, out var item);
            if (item is not IShellLinkW link)
                continue;
            var arguments = new StringBuilder(1024);
            link.GetArguments(arguments, arguments.Capacity);
            var parts = arguments.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[0] == ConnectSwitch)
                ids.Add(parts[1]);
        }
        return ids;
    }

    // The id survives renames and moves between groups and needs no quoting.
    private static IShellLinkW CreateLink(string exe, ServerEntry server)
    {
        var link = Create<IShellLinkW>(CLSID_ShellLink);
        link.SetPath(exe);
        link.SetArguments($"{ConnectSwitch} {server.Id}");
        link.SetIconLocation(exe, 0);
        link.SetDescription($"Připojit – {server.Address}");

        var title = new PROPVARIANT { vt = VT_LPWSTR, pointer = Marshal.StringToCoTaskMemUni(server.Label) };
        try
        {
            var store = (IPropertyStore)link;
            var key = PKEY_Title;
            store.SetValue(ref key, ref title);
            store.Commit();
        }
        finally
        {
            PropVariantClear(ref title);
        }
        return link;
    }

    private static T Create<T>(Guid clsid) => (T)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, throwOnError: true)!)!;

    private const ushort VT_LPWSTR = 31;

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    // Only the string variant is needed; the trailing field pads the union to its full size on 64-bit.
    [StructLayout(LayoutKind.Explicit)]
    private struct PROPVARIANT
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public IntPtr pointer;
        [FieldOffset(16)] public IntPtr padding;
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PROPVARIANT pvar);

    [ComImport, Guid("6332DEBF-87B5-4670-90C0-5E57B408A49E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICustomDestinationList
    {
        void SetAppID([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
        [PreserveSig] int BeginList(out uint pcMinSlots, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        [PreserveSig] int AppendCategory([MarshalAs(UnmanagedType.LPWStr)] string pszCategory, IObjectArray poa);
        void AppendKnownCategory(int category);
        [PreserveSig] int AddUserTasks(IObjectArray poa);
        [PreserveSig] int CommitList();
        void GetRemovedDestinations(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
        void DeleteList([MarshalAs(UnmanagedType.LPWStr)] string pszAppID);
        [PreserveSig] int AbortList();
    }

    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectArray
    {
        void GetCount(out uint pcObjects);
        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);
    }

    [ComImport, Guid("5632B1A4-E38A-400A-928A-D4CD63230295"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IObjectCollection
    {
        // IObjectArray
        void GetCount(out uint pcObjects);
        void GetAt(uint uiIndex, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object ppv);

        void AddObject([MarshalAs(UnmanagedType.Interface)] object punk);
        void AddFromArray(IObjectArray poaSource);
        void RemoveObjectAt(uint uiIndex);
        void Clear();
    }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out ushort pwHotkey);
        void SetHotkey(ushort wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint cProps);
        void GetAt(uint iProp, out PROPERTYKEY pkey);
        void GetValue(ref PROPERTYKEY key, out PROPVARIANT pv);
        void SetValue(ref PROPERTYKEY key, ref PROPVARIANT pv);
        void Commit();
    }
}
