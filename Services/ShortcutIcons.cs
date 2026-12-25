using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace KoklukBedrockModloader;

// Windows 11 draws the taskbar button with the icon of the matching Start menu shortcut and ignores
// the window icon, so the chosen icon also has to be written to the launcher's own shortcuts.
internal static class ShortcutIcons
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink { }

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int capacity, nint findData, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int capacity);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder directory, int capacity);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string directory);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int capacity);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
        void GetHotkey(out short hotkey);
        void SetHotkey(short hotkey);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder icon, int capacity, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string icon, int index);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern void SHChangeNotify(int change, uint flags, string item, nint unused);

    // Only shortcuts that start this exact executable are changed.
    // Returns the launcher's shortcut in the last folder (pinned items), if there is one.
    internal static string? Apply(string iconFile, string executable, string[] folders)
    {
        string? pinned = null;
        foreach (string folder in folders.Where(Directory.Exists))
        foreach (string shortcut in Directory.GetFiles(folder, "*.lnk"))
        {
            object? link = null;
            try
            {
                link = new ShellLink();
                var file = (IPersistFile)link;
                file.Load(shortcut, 2 /* STGM_READWRITE */);
                var shell = (IShellLinkW)link;
                var text = new StringBuilder(1024);
                shell.GetPath(text, text.Capacity, 0, 0);
                if (!text.ToString().Equals(executable, StringComparison.OrdinalIgnoreCase)) continue;
                if (folder == folders[^1]) pinned = shortcut;
                shell.GetIconLocation(text.Clear(), text.Capacity, out int index);
                if (index == 0 && text.ToString().Equals(iconFile, StringComparison.OrdinalIgnoreCase)) continue;
                shell.SetIconLocation(iconFile, 0);
                file.Save(shortcut, true);
                SHChangeNotify(0x2000 /* SHCNE_UPDATEITEM */, 0x0005 /* SHCNF_PATHW */, shortcut, 0);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException) { }
            finally { if (link != null) Marshal.FinalReleaseComObject(link); }
        }
        return pinned;
    }

    internal static void WriteIcon(string path, Func<int, Bitmap> render)
    {
        int[] sizes = [16, 24, 32, 48, 256];
        var images = sizes.Select(size =>
        {
            using var bitmap = render(size);
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            return png.ToArray();
        }).ToArray();
        using var output = new MemoryStream();
        using (var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((short)0); writer.Write((short)1); writer.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                byte side = (byte)(sizes[i] == 256 ? 0 : sizes[i]);
                writer.Write(side); writer.Write(side); writer.Write((short)0);
                writer.Write((short)1); writer.Write((short)32);
                writer.Write(images[i].Length); writer.Write(offset);
                offset += images[i].Length;
            }
            foreach (var image in images) writer.Write(image);
        }
        File.WriteAllBytes(path, output.ToArray());
    }
}
