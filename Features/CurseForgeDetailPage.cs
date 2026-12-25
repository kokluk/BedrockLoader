using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    CurseDetailView? curseDetail;

    // Covers everything below the title bar and repeats the status line at the bottom.
    sealed class CurseDetailView : TableLayoutPanel
    {
        internal Action? CloseRequested;
        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys != Keys.Escape) return base.ProcessCmdKey(ref message, keys);
            CloseRequested?.Invoke();
            return true;
        }
    }

    void CloseCurseDetail()
    {
        var view = curseDetail;
        curseDetail = null;
        view?.Dispose();
    }

    async void ShowCurseDetail(CursePack pack, Func<Task> install, CancellationToken pageCancel)
    {
        CloseCurseDetail();
        var view = new CurseDetailView { ColumnCount = 1, RowCount = 3, Tag = "page", Margin = Padding.Empty, BackColor = Surface };
        curseDetail = view;
        view.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        view.RowStyles.Add(new RowStyle(SizeType.Absolute, S(52)));
        view.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        view.RowStyles.Add(new RowStyle(SizeType.Absolute, StatusHeight));
        view.CloseRequested = CloseCurseDetail;

        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Tag = "page", Margin = Padding.Empty, Padding = new Padding(S(10), S(7), S(10), S(7)) };
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(104)));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(172)));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(42)));
        var back = MakeButton("‹  " + T("Back", "Geri"), CloseCurseDetail);
        var title = WrappedText(pack.Name, 12, true);
        title.Dock = DockStyle.Fill; title.TextAlign = ContentAlignment.MiddleLeft; title.AutoEllipsis = true;
        var download = MakeButton(T("Download & install", "İndir ve kur"), () => { }, icon: "download");
        download.Tag = "primary";
        download.Enabled = pack.CanDistribute && !installingCursePack;
        download.Click += async (_, _) =>
        {
            download.Enabled = false;
            try { await install(); }
            finally { if (!download.IsDisposed) download.Enabled = true; }
        };
        var website = new SymbolButton { Symbol = "external", Tag = "icon", AccessibleName = T("Open website", "Web sitesini aç") };
        website.Click += (_, _) => OpenUrl(pack.Website.AbsoluteUri);
        var tip = new ToolTip();
        tip.SetToolTip(website, website.AccessibleName);
        foreach (var (button, column) in new (Control, int)[] { (back, 0), (title, 1), (download, 2), (website, 3) })
        {
            button.Margin = new Padding(column == 0 ? 0 : S(6), 0, 0, 0);
            button.Dock = DockStyle.Fill;
            if (button is AnimatedRoundButton) button.Font = LauncherFont.Create(9);
            bar.Controls.Add(button, column, 0);
        }
        var host = new Panel { Dock = DockStyle.Fill, Tag = "page", Margin = Padding.Empty };
        var message = WrappedText(T("Loading the CurseForge page…", "CurseForge sayfası yükleniyor…"), 11);
        message.Dock = DockStyle.Fill; message.TextAlign = ContentAlignment.MiddleCenter;
        host.Controls.Add(message);
        view.Controls.Add(bar, 0, 0); view.Controls.Add(host, 0, 1);
        var progress = new SoftStatusLabel { Dock = DockStyle.Fill, Margin = Padding.Empty, Font = status.Font, Text = status.Text, IconColor = Accent };
        view.Controls.Add(progress, 0, 2);

        void Fit() => view.Bounds = new Rectangle(Padding.Left, Padding.Top + HeaderHeight, Math.Max(0, ClientSize.Width - Padding.Horizontal),
            Math.Max(0, ClientSize.Height - Padding.Vertical - HeaderHeight));
        void FormLaidOut(object? sender, LayoutEventArgs e) => Fit();
        void StatusChanged(object? sender, EventArgs e) => progress.Text = status.Text;
        var lifetime = CancellationTokenSource.CreateLinkedTokenSource(pageCancel);
        lifetime.CancelAfter(TimeSpan.FromSeconds(30));
        Layout += FormLaidOut;
        status.TextChanged += StatusChanged;
        view.Disposed += (_, _) => { Layout -= FormLaidOut; status.TextChanged -= StatusChanged; lifetime.Cancel(); lifetime.Dispose(); tip.Dispose(); };
        Fit();
        Controls.Add(view);
        view.BringToFront();
        RecolorTree(view);
        view.BackColor = Surface;
        back.Focus();

        bool Current() => !IsDisposed && !view.IsDisposed && curseDetail == view;
        WebView2? web = null;
        try
        {
            var details = await CurseForgeApi.DetailsAsync(CurseHttp, ReadCurseKey(), pack, lifetime.Token);
            if (!Current()) return;
            web = new WebView2
            {
                Dock = DockStyle.Fill, Visible = false, DefaultBackgroundColor = Surface,
                // Only cache files live here, outside the data folder that the launcher can delete while running.
                CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(Path.GetTempPath(), "BedrockLoader", "WebView2") }
            };
            host.Controls.Add(web);
            await web.EnsureCoreWebView2Async();
            if (!Current()) return;
            RestrictCursePage(web.CoreWebView2);
            web.ZoomFactor = Ui.Scale;
            web.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = true; BeginInvoke(CloseCurseDetail); } };
            web.NavigationCompleted += (_, _) =>
            {
                if (!Current()) return;
                message.Visible = false;
                web.Visible = true;
                web.BringToFront();
            };
            web.NavigateToString(CurseForgeApi.BuildPage(pack, details,
                new CursePageStyle(ColorTranslator.ToHtml(Surface), ColorTranslator.ToHtml(SurfaceAlt), ColorTranslator.ToHtml(TextColor),
                    ColorTranslator.ToHtml(Muted), ColorTranslator.ToHtml(Accent), lightMode),
                new CursePageLabels(english ? "en" : "tr", T("downloads", "indirme"), T("Updated", "Güncelleme"), T("Photos", "Fotoğraflar"),
                    T("Videos", "Videolar"), T("Description", "Açıklama"), T("Close", "Kapat"))));
        }
        catch (Exception ex)
        {
            if (!Current()) return;
            LogAction($"CurseForge page could not be shown: {ex.Message}", $"CurseForge sayfası gösterilemedi: {ex.Message}");
            if (web != null) web.Visible = false;
            message.Text = ex is WebView2RuntimeNotFoundException
                ? T("Microsoft Edge WebView2 is required to show this page. The button at the top right opens it in your browser.",
                    "Bu sayfayı göstermek için Microsoft Edge WebView2 gerekiyor. Sağ üstteki düğme sayfayı tarayıcında açar.")
                : T("The page could not be loaded. The button at the top right opens it in your browser.",
                    "Sayfa yüklenemedi. Sağ üstteki düğme sayfayı tarayıcında açar.");
        }
    }

    // The description is written by third parties, so it may only show content. Links open in the browser.
    void RestrictCursePage(CoreWebView2 core)
    {
        core.Settings.IsScriptEnabled = false;
        core.Settings.IsWebMessageEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        bool loaded = false;
        core.NavigationStarting += (_, e) =>
        {
            if (!loaded) { loaded = true; return; }
            e.Cancel = true;
            if (e.IsUserInitiated) OpenLink(e.Uri);
        };
        core.NewWindowRequested += (_, e) => { e.Handled = true; if (e.IsUserInitiated) OpenLink(e.Uri); };
        core.DownloadStarting += (_, e) => e.Cancel = true;
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;

        void OpenLink(string address) { if (CurseForgeApi.ResolveLink(address) is { } link) OpenUrl(link.AbsoluteUri); }
    }
}
