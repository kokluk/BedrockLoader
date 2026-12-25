using System.Runtime.InteropServices;

namespace KoklukBedrockModloader;

// Every size in the interface is written for a window of about 1240 x 760 and grows with the window,
// so buttons and text stay easy to hit and read in full screen. Small windows use the sizes as written.
internal static class Ui
{
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    static readonly float PointScale = 96f / Math.Max(96, GetDpiForSystem());

    internal static float Scale { get; set; } = 1;
    internal static int S(int value) => (int)MathF.Round(value * Scale);
    // Font sizes follow the same scale as the boxes around them, whatever the display scaling is.
    internal static float F(float value) => value * Scale * PointScale;
    internal static float Fit(Size window) =>
        Math.Clamp(MathF.Floor(Math.Min(window.Width / 1240f, window.Height / 760f) * 10 + .01f) / 10, 1, 2);
}

public sealed partial class MainForm
{
    const int WindowWidth = 1180, WindowHeight = 720;
    FormWindowState lastWindowState;
    bool scalePending, rescaling;

    protected override void OnSizeChanged(EventArgs e)
    {
        if (!IsHandleCreated || WindowState == FormWindowState.Minimized || WindowState == lastWindowState) { base.OnSizeChanged(e); return; }
        lastWindowState = WindowState;
        // The new interface is in place before the window is painted at its new size, so the old one is never stretched to it first.
        SuspendLayout();
        try
        {
            FitFrame();
            FitScale();
            base.OnSizeChanged(e);
        }
        finally { ResumeLayout(true); }
        bool maximized = WindowState == FormWindowState.Maximized;
        if (settings.WindowMaximized == maximized) return;
        settings.WindowMaximized = maximized;
        _ = SaveWindowStateAsync();
    }

    // The disk can wait until the window has finished moving.
    async Task SaveWindowStateAsync()
    {
        await Task.Delay(700);
        if (!IsDisposed) SaveSettings();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        FitScale();
    }

    // Windows lets a maximized window reach past the screen by its resize frame, so that part stays empty.
    // Otherwise the resize perimeter stays on the form itself, outside child panels.
    void FitFrame()
    {
        int inset = WindowState == FormWindowState.Maximized ? Math.Clamp(Screen.FromHandle(Handle).WorkingArea.Left - Left, 0, 32) : 4;
        if (Padding.Left != inset) Padding = new Padding(inset);
    }

    // Rebuilds the interface at the size that suits the window. Work in progress is never interrupted for it.
    void FitScale()
    {
        if (IsDisposed || !IsHandleCreated || WindowState == FormWindowState.Minimized) return;
        float wanted = Ui.Fit(ClientSize);
        scalePending = false;
        if (wanted == Ui.Scale) return;
        if (curseDetail != null || installingCursePack || installingCatalogMod || updatesBusy || currentPage.StartsWith("Curse", StringComparison.Ordinal))
        {
            // Applied when another page is opened.
            scalePending = true;
            return;
        }
        string text = status.Text;
        Ui.Scale = wanted;
        SuspendLayout();
        try
        {
            Font = LauncherFont.Create(9);
            foreach (var list in new[] { modList, resourcePackList, behaviorPackList }) ((SpacedCheckedListBox)list).RefreshItemHeight();
            rescaling = true;
            BuildShellRefresh();
        }
        finally { rescaling = false; ResumeLayout(true); }
        status.Text = text;
    }
}
