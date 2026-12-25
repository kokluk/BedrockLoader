using System.Runtime.InteropServices;

namespace KoklukBedrockModloader;

// Without its own ID, Windows 11 matches the window to the Start menu shortcut and keeps showing
// that shortcut's cached icon. Icons are cached per ID, so each look gets an ID of its own.
internal static class TaskbarIdentity
{
    const string AppId = "Kokluk.BedrockLoader";

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey(int id)
    {
        public Guid Format = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"); // System.AppUserModel
        public int Id = id;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PropVariant
    {
        public ushort Type, Reserved1, Reserved2, Reserved3;
        public nint Value, Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(in PropertyKey key, out PropVariant value);
        void SetValue(in PropertyKey key, in PropVariant value);
        void Commit();
    }

    [DllImport("shell32.dll")]
    static extern int SHGetPropertyStoreForWindow(nint window, in Guid iid, out IPropertyStore store);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetPropertyStoreFromParsingName(string path, nint context, int flags, in Guid iid, out IPropertyStore store);

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    // The relaunch values let the user pin the running window; the ID has to be written last.
    internal static void Set(nint window, string executable, string iconFile, string? pinnedShortcut)
    {
        string? id = pinnedShortcut == null ? $"{AppId}.{Path.GetFileNameWithoutExtension(iconFile)}" : ReadId(pinnedShortcut);
        // A pinned shortcut without an ID only groups with a window that has none either.
        if (id == null) return;
        Write(window, [(2, $"\"{executable}\""), (4, "BedrockLoader"), (3, iconFile + ",0"), (5, id)]);
    }

    // Windows requires window properties to be removed before the window closes.
    internal static void Clear(nint window) => Write(window, [(5, null), (2, null), (4, null), (3, null)]);

    static void Write(nint window, (int Id, string? Text)[] values)
    {
        if (SHGetPropertyStoreForWindow(window, typeof(IPropertyStore).GUID, out var store) != 0) return;
        try
        {
            foreach (var (id, text) in values)
            {
                var value = text == null ? default : new PropVariant { Type = 31 /* VT_LPWSTR */, Value = Marshal.StringToCoTaskMemUni(text) };
                try { store.SetValue(new PropertyKey(id), value); }
                finally { PropVariantClear(ref value); }
            }
        }
        catch (COMException) { }
        finally { Marshal.ReleaseComObject(store); }
    }

    static string? ReadId(string shortcut)
    {
        if (SHGetPropertyStoreFromParsingName(shortcut, 0, 0, typeof(IPropertyStore).GUID, out var store) != 0) return null;
        try
        {
            store.GetValue(new PropertyKey(5), out var value);
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : null; }
            finally { PropVariantClear(ref value); }
        }
        catch (COMException) { return null; }
        finally { Marshal.ReleaseComObject(store); }
    }
}
