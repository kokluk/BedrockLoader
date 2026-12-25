using System.Diagnostics;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    readonly CancellationTokenSource updatesLifetime = new();
    UpdateRelease? availableRelease;
    bool updatesBusy;
    string updateMessageEn = "Check for a new version when you are ready.";
    string updateMessageTr = "Yeni sürüm olup olmadığını kontrol edebilirsin.";
    int updatePercent = -1;
    bool updateFailed;
    string? shownNotes;
    DateTime updateCheckedAt;
    string NotesState => availableRelease?.Tag ?? (updatesBusy || updateCheckedAt == default ? "loading" : "missing");
    UpdateCard? updateCard;
    Button? checkUpdateButton, installUpdateButton;

    void BuildUpdatesPage()
    {
        var card = new UpdateCard();
        updateCard = card;
        var install = MakeButton(T("Download and install", "İndir ve kur"), InstallUpdate, 172, "download"); install.Tag = "primary";
        var check = MakeButton(T("Check now", "Şimdi denetle"), CheckUpdates, 162, "update"); check.Tag = "card-button";
        var releases = MakeButton(T("All versions", "Tüm sürümler"), () => OpenUrl(ReleaseUpdates.ReleasesPage), 162, "external"); releases.Tag = "card-button";
        installUpdateButton = install; checkUpdateButton = check;
        foreach (var button in new[] { install, check, releases })
        {
            card.Buttons.Add(button);
            card.Controls.Add(button);
            button.VisibleChanged += (_, _) => card.Arrange();
        }
        var blocks = new List<(Control Block, Func<int, int> Height)> { (card, _ => S(154)) };
        // Always the notes of the newest release on GitHub, whichever version is installed.
        shownNotes = NotesState;
        blocks.Add(InColumns(availableRelease is { } release
            ? MakeNotes(T($"New in {release.Tag}", $"{release.Tag} sürümündeki yenilikler"), ReleaseUpdates.LocalizeNotes(release.Notes, english))
            : new InfoList(this, [], T("Newest release", "Son sürüm"), shownNotes == "loading"
                ? T("Reading the notes from GitHub…", "Notlar GitHub’dan alınıyor…")
                : T("The notes could not be read from GitHub. Try Check now.", "Notlar GitHub’dan alınamadı. Şimdi denetle ile tekrar dene."))));
        BuildStackedPage([.. blocks]);
        AddPageHeading(T("What's new", "Yenilikler"), T("Updates of the launcher and what they change.", "Launcher güncellemeleri ve getirdikleri."));
        RenderUpdateState();
        if (!updatesBusy && DateTime.UtcNow - updateCheckedAt > TimeSpan.FromMinutes(10)) BeginInvoke(CheckUpdates);
    }

    string InstalledNotes()
    {
        using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("BedrockLoader.ReleaseNotes.md");
        if (stream == null) return "";
        using var reader = new StreamReader(stream);
        return ReleaseUpdates.LocalizeNotes(reader.ReadToEnd(), english);
    }

    void RenderUpdateState()
    {
        if (IsDisposed) return;
        bool hasNewVersion = ReleaseUpdates.ShouldNotify(availableRelease);
        if (updateLauncher is { IsDisposed: false })
        {
            updateLauncher.ShowUpdateBadge = hasNewVersion;
            updateLauncher.AccessibleDescription = hasNewVersion ? T("1 new update available", "1 yeni güncelleme var") : T("Updates", "Güncellemeler");
        }
        if (currentPage != "Updates") return;
        // Notes that arrive while the page is open replace the ones shown.
        if (!updatesBusy && updateCard is { IsDisposed: false } && shownNotes != NotesState)
        {
            shownNotes = NotesState;
            BeginInvoke(() => { if (currentPage == "Updates") ShowPage("Updates", force: true); });
        }
        if (checkUpdateButton != null) checkUpdateButton.Enabled = !updatesBusy;
        if (installUpdateButton != null)
        {
            bool canInstall = hasNewVersion && availableRelease is { CanInstall: true };
            installUpdateButton.Visible = canInstall;
            installUpdateButton.Enabled = !updatesBusy && canInstall;
        }
        if (updateCard is not { IsDisposed: false } card) return;
        var gold = Color.FromArgb(196, 138, 34);
        var (title, icon, tile) = updatesBusy && updatePercent >= 0 ? (T("Downloading the update", "Güncelleme indiriliyor"), "download", PlayGreen)
            : updatesBusy ? (T("Checking for updates", "Güncellemelere bakılıyor"), "update", Color.FromArgb(76, 73, 71))
            : updateFailed ? (T("Could not check for updates", "Güncellemelere bakılamadı"), "question", Color.FromArgb(178, 48, 48))
            : hasNewVersion ? (T($"{availableRelease!.Tag} is ready", $"{availableRelease!.Tag} hazır"), "download", gold)
            : availableRelease != null ? (T("You are up to date", "En güncel sürümdesin"), "check-mark", PlayGreen)
            : (T($"BedrockLoader {DisplayVersion}", $"BedrockLoader {DisplayVersion}"), "update", Color.FromArgb(76, 73, 71));
        card.Show(title, T($"Installed: {DisplayVersion}", $"Kurulu sürüm: {DisplayVersion}") + ".  " + T(updateMessageEn, updateMessageTr), icon, tile, updatePercent);
        card.Arrange();
    }

    void UpdateFeedback(string en, string tr, int percent = -1, bool failed = false)
    {
        updateMessageEn = en; updateMessageTr = tr; updatePercent = percent; updateFailed = failed;
        RenderUpdateState();
    }

    async void CheckUpdates() => await CheckUpdatesAsync();

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshMinecraftUsageMonitoring();
        ShowInstalledReleaseNotes();
        await CheckUpdatesAsync();
        if (IsDisposed || !Visible || availableRelease is not { } release || !ReleaseUpdates.ShouldNotify(release)) return;
        string notes = ReleaseUpdates.LocalizeNotes(release.Notes, english);
        string message = T($"{release.Tag} is available.", $"{release.Tag} güncellemesi var.");
        if (!string.IsNullOrWhiteSpace(notes)) message += "\n\n" + notes;
        if (ShowThemedPopup(T("Update available", "Güncelleme var"), message, true,
            release.CanInstall ? T("Download and install", "İndir ve kur") : T("View release", "Sürümü aç"),
            cancelLabel: T("Later", "Daha sonra")) != DialogResult.Yes) return;
        if (release.CanInstall) InstallUpdateCore(approved: true);
        else OpenUrl(release.Page.AbsoluteUri);
    }

    async Task CheckUpdatesAsync()
    {
        if (updatesBusy) return;
        updatesBusy = true;
        updateCheckedAt = DateTime.UtcNow;
        UpdateFeedback("Checking for updates…", "Güncellemeler kontrol ediliyor…");
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(updatesLifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(30));
            availableRelease = await ReleaseUpdates.CheckAsync(Http, timeout.Token);
            if (availableRelease == null) UpdateFeedback("No public release is available yet. The update channel may not be ready or accessible.", "Henüz erişilebilir bir sürüm yok. Güncelleme kanalı hazır olmayabilir veya erişime kapalı olabilir.");
            else if (availableRelease.Version <= ReleaseUpdates.CurrentVersion) UpdateFeedback("You are using the latest version.", "En güncel sürümü kullanıyorsun.");
            else if (!availableRelease.CanInstall) UpdateFeedback($"Version {availableRelease.Tag} is available, but a verified x64 installer has not been published. Open releases for details.", $"{availableRelease.Tag} sürümü var; doğrulanabilir x64 kurulum dosyası henüz yayınlanmamış. Sürümler sayfasını açabilirsin.");
            else UpdateFeedback($"Version {availableRelease.Tag} is available ({availableRelease.Size / 1048576d:F1} MB). Installation requires your approval.", $"{availableRelease.Tag} sürümü hazır ({availableRelease.Size / 1048576d:F1} MB). Kurulum senin onayınla başlayacak.");
        }
        catch (OperationCanceledException) { if (!IsDisposed) UpdateFeedback("The check was canceled or timed out. You can try again.", "Kontrol iptal edildi veya zaman aşımına uğradı. Tekrar deneyebilirsin.", failed: true); }
        catch (Exception ex) { LogAction($"Update check failed: {ex.Message}", $"Güncelleme denetimi başarısız: {ex.Message}"); UpdateFeedback("Updates could not be checked. Check your connection and try again.", "Güncellemeler kontrol edilemedi. Bağlantını kontrol edip tekrar dene.", failed: true); }
        finally { updatesBusy = false; RenderUpdateState(); }
    }

    void InstallUpdate() => InstallUpdateCore(approved: false);

    async void InstallUpdateCore(bool approved)
    {
        if (updatesBusy || availableRelease is not { CanInstall: true } release || release.Version <= ReleaseUpdates.CurrentVersion) return;
        if (!approved && ShowThemedPopup(T("Update approval", "Güncelleme onayı"),
            T($"Download and install {release.Tag}?\n\nSource: {release.Page}\n\nAfter verification, the setup wizard will open and BedrockLoader will close. Your mods and settings will be kept.",
            $"{release.Tag} sürümü indirilip kurulsun mu?\n\nKaynak: {release.Page}\n\nDoğrulamadan sonra kurulum sihirbazı açılacak ve BedrockLoader kapanacak. Modların ve ayarların korunacak."),
            true, T("Download and install", "İndir ve kur")) != DialogResult.Yes) return;
        updatesBusy = true;
        string? staged = null;
        try
        {
            UpdateFeedback("Starting…", "Başlıyor…", 0);
            string folder = Path.Combine(appDataRoot, "Updates", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(folder);
            staged = Path.Combine(folder, "setup.download");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(updatesLifetime.Token); timeout.CancelAfter(TimeSpan.FromMinutes(10));
            var clock = Stopwatch.StartNew();
            await ReleaseUpdates.DownloadAsync(Http, release, staged, bytes =>
            {
                if (clock.ElapsedMilliseconds < 150) return;
                int percent = (int)(bytes * 100 / release.Size);
                UpdateFeedback($"{percent}% of {release.Size / 1048576d:F1} MB", $"{release.Size / 1048576d:F1} MB, %{percent}", percent); clock.Restart();
            }, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            string setup = Path.Combine(folder, "BedrockLoader-Setup.exe"); File.Move(staged, setup); staged = null;
            var start = new ProcessStartInfo(setup) { UseShellExecute = true };
            start.ArgumentList.Add("/SP-"); start.ArgumentList.Add(english ? "/LANG=english" : "/LANG=turkish");
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"))) start.ArgumentList.Add("/DIR=" + AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            if (Process.Start(start) == null) throw new IOException("Setup did not start / Kurulum başlatılamadı.");
            LogAction($"Started verified update installer: {release.Tag}", $"Doğrulanmış güncelleme yükleyicisi başlatıldı: {release.Tag}"); CloseToDesktop();
        }
        catch (OperationCanceledException) { if (!IsDisposed) UpdateFeedback("The download was canceled or timed out.", "İndirme iptal edildi veya zaman aşımına uğradı."); }
        catch (Exception ex) { LogAction($"Update installation failed: {ex.Message}", $"Güncelleme kurulamadı: {ex.Message}"); if (!IsDisposed) { UpdateFeedback("The update could not be installed. You can try again.", "Güncelleme kurulamadı. Tekrar deneyebilirsin."); ShowThemedPopup(T("Update failed", "Güncelleme başarısız"), ex.Message); } }
        finally
        {
            if (staged != null) { try { File.Delete(staged); } catch { } }
            updatesBusy = false; RenderUpdateState();
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        presenceLifetime.Cancel();
        StopMinecraftUsageMonitoring();
        DisposeTray();
        updatesLifetime.Cancel(); updatesLifetime.Dispose(); base.OnFormClosed(e);
    }
}
