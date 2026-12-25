using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    Button? minecraftLaunchButton;

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (ReturnMainGameData()) BeginInvoke(() => ShowPage(currentPage, force: true));
        if (currentPage != "Home") return;
        if (cinnabarMode) RefreshCinnabarButton();
        else if (minecraftLaunchButton is { IsDisposed: false } button)
        {
            RefreshMinecraftButton(button);
            if (homeHero?.Controls["version"] is DockButton version) RefreshHomeVersion(version);
            // The game may have been installed while the launcher was open.
            if (LauncherArt.Hero == null) _ = LoadShellArtAsync();
        }
    }

    void RefreshMinecraftButton(Button button)
    {
        bool ready = settings.UseMinecraftPreview ? MinecraftInstallation.HasPreview() : MinecraftInstallation.IsInstalled(settings.ContentPath);
        button.Text = ready ? T("PLAY", "OYNA") : T("INSTALL", "YÜKLE");
        button.AccessibleName = ready ? T("Launch Minecraft", "Minecraft'ı başlat") : T("Install Minecraft", "Minecraft'ı yükle");
    }
}

internal static partial class MinecraftInstallation
{
    // Query registrations for this Windows user, not leftover AppData pack folders.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetPackagesByPackageFamily(string family, ref uint count, IntPtr names, ref uint length, IntPtr buffer);

    static readonly string[] Families = ["Microsoft.MinecraftUWP_8wekyb3d8bbwe", "Microsoft.MinecraftWindows_8wekyb3d8bbwe"];

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern int GetPackagePathByFullName(string packageFullName, ref uint length, System.Text.StringBuilder? path);

    internal static IReadOnlyList<string> FindGameDirectories(string contentPath)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (HasGameExecutable(contentPath)) result.Add(Path.GetFullPath(contentPath.Trim().Trim('"')));
        foreach (string drive in Environment.GetLogicalDrives())
        {
            string path = Path.Combine(drive, "XboxGames", "Minecraft for Windows", "Content");
            if (HasGameExecutable(path)) result.Add(path);
        }
        foreach (string family in Families)
        {
            uint count = 0, length = 0;
            if (GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref length, IntPtr.Zero) != 122 ||
                count is 0 or > 256 || length is 0 or > 65536) continue;
            IntPtr names = Marshal.AllocHGlobal(checked((int)count * IntPtr.Size));
            IntPtr buffer = IntPtr.Zero;
            try
            {
                buffer = Marshal.AllocHGlobal(checked((int)length * 2));
                if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0) continue;
                for (int i = 0; i < count; i++)
                {
                    string? fullName = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                    if (string.IsNullOrEmpty(fullName)) continue;
                    uint capacity = 0;
                    if (GetPackagePathByFullName(fullName, ref capacity, null) != 122 || capacity is 0 or > 32768) continue;
                    var path = new System.Text.StringBuilder((int)capacity);
                    if (GetPackagePathByFullName(fullName, ref capacity, path) == 0) result.Add(path.ToString());
                }
            }
            finally { Marshal.FreeHGlobal(names); if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer); }
        }
        return result.ToArray();
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int GetPackageFamilyName(SafeProcessHandle process, ref uint length, StringBuilder? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref int length);

    internal sealed record RunningGame(int Pid, DateTime StartedUtc, string? Version);

    internal static RunningGame? FindRunningGame(string contentPath, RunningGame? previous = null, string? modProfile = null)
    {
        IReadOnlyList<string>? installs = null;
        var candidates = new List<RunningGame>();
        foreach (string name in new[] { "Minecraft.Windows", "Minecraft", "MinecraftUWP", "Minecraft.Win10.DX11" })
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    var started = process.StartTime.ToUniversalTime();
                    if (previous?.Pid == process.Id && previous.StartedUtc == started && !process.HasExited)
                    {
                        candidates.Add(previous);
                        continue;
                    }
                    using var handle = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, process.Id);
                    if (handle.IsInvalid) continue;
                    int length = 32768;
                    var image = new StringBuilder(length);
                    string? exe = QueryFullProcessImageName(handle, 0, image, ref length) ? image.ToString() : null;
                    if (!IsBedrockPackage(handle))
                    {
                        if (exe is null) continue;
                        bool fromProfile = name is ("Minecraft.Windows" or "Minecraft.Win10.DX11") &&
                            string.Equals(Path.GetDirectoryName(exe), modProfile, StringComparison.OrdinalIgnoreCase);
                        if (!fromProfile && name != "Minecraft.Windows") continue;
                        installs ??= FindGameDirectories(contentPath);
                        if (!fromProfile && !installs.Contains(Path.GetDirectoryName(exe), StringComparer.OrdinalIgnoreCase)) continue;
                    }
                    string? version = null;
                    if (exe is not null)
                    {
                        try
                        {
                            var info = FileVersionInfo.GetVersionInfo(exe);
                            if (info.FileMajorPart > 0)
                                version = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart).ToString();
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                    }
                    if (!process.HasExited) candidates.Add(new RunningGame(process.Id, started, version));
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or UnauthorizedAccessException) { }
            }
        }
        return candidates.OrderByDescending(game => game.StartedUtc).FirstOrDefault();
    }

    static bool IsBedrockPackage(SafeProcessHandle handle)
    {
        try
        {
            uint length = 0;
            if (GetPackageFamilyName(handle, ref length, null) != 122 || length is 0 or > 256) return false;
            var family = new StringBuilder((int)length);
            return GetPackageFamilyName(handle, ref length, family) == 0 &&
                (Families.Contains(family.ToString(), StringComparer.OrdinalIgnoreCase) ||
                 family.ToString().Equals("Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe", StringComparison.OrdinalIgnoreCase));
        }
        catch (Win32Exception) { return false; }
    }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appId,
            [MarshalAs(UnmanagedType.LPWStr)] string? arguments, uint options, out uint processId);
    }

    const string PreviewFamily = "Microsoft.MinecraftWindowsBeta_8wekyb3d8bbwe";
    internal static bool HasPreview()
    {
        uint count = 0, length = 0;
        return GetPackagesByPackageFamily(PreviewFamily, ref count, IntPtr.Zero, ref length, IntPtr.Zero) == 122 && count > 0;
    }

    internal static Version? InstalledVersion()
    {
        uint count = 0, length = 0;
        if (GetPackagesByPackageFamily(Families[0], ref count, IntPtr.Zero, ref length, IntPtr.Zero) != 122 ||
            count is 0 or > 256 || length is 0 or > 65536) return null;
        IntPtr names = Marshal.AllocHGlobal(checked((int)count * IntPtr.Size)), buffer = Marshal.AllocHGlobal(checked((int)length * 2));
        try
        {
            if (GetPackagesByPackageFamily(Families[0], ref count, names, ref length, buffer) != 0) return null;
            Version? newest = null;
            for (int i = 0; i < count; i++)
            {
                // Microsoft.MinecraftUWP_1.26.7101.0_x64__8wekyb3d8bbwe
                string? name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(names, i * IntPtr.Size));
                if (Version.TryParse(name?.Split('_').ElementAtOrDefault(1), out var version) && (newest == null || version > newest)) newest = version;
            }
            return newest;
        }
        finally { Marshal.FreeHGlobal(names); Marshal.FreeHGlobal(buffer); }
    }

    internal static bool TryLaunch(string contentPath, bool preview = false)
    {
        var type = Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"));
        object? instance = null;
        try
        {
            if (type is not null && (instance = Activator.CreateInstance(type)) is IApplicationActivationManager manager)
                foreach (string family in preview ? new[] {PreviewFamily} : Families)
                    foreach (string app in new[] { "!Game", "!App" }) // Current and older packages name their entry differently.
                        if (manager.ActivateApplication(family + app, null, 0, out uint processId) >= 0 && processId != 0)
                            return true;
        }
        catch (COMException) { }
        finally { if (instance is not null) Marshal.ReleaseComObject(instance); }

        if (preview) return false;
        foreach (string directory in FindGameDirectories(contentPath))
        {
            string executable = Path.Combine(directory, "Minecraft.Windows.exe");
            if (!File.Exists(executable)) continue;
            try
            {
                using var process = Process.Start(new ProcessStartInfo(executable) { WorkingDirectory = directory });
                if (process is not null) return true;
            }
            catch (Win32Exception) { }
        }
        return false;
    }

    internal static bool IsInstalled(string contentPath)
    {
        if (HasGameExecutable(contentPath)) return true;
        foreach (string drive in Environment.GetLogicalDrives())
            if (HasGameExecutable(Path.Combine(drive, "XboxGames", "Minecraft for Windows", "Content"))) return true;
        foreach (string family in Families)
        {
            uint count = 0, length = 0;
            int result = GetPackagesByPackageFamily(family, ref count, IntPtr.Zero, ref length, IntPtr.Zero);
            if ((result == 122 || result == 0) && count > 0) return true;
        }
        return false;
    }

    internal static bool HasGameExecutable(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            path = path.Trim().Trim('"');
            return File.Exists(Path.Combine(path, "Minecraft.Windows.exe"));
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }
}
