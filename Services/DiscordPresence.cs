using DiscordRPC;

namespace KoklukBedrockModloader;

public sealed partial class MainForm
{
    const string DefaultDiscordApplicationId = "1567637573680238662";
    readonly CancellationTokenSource presenceLifetime = new();
    readonly SemaphoreSlim presenceChanged = new(0, 1);
    DiscordOptions presenceOptions = new();
    bool presenceStarted;

    void StartDiscordPresence()
    {
        if (presenceStarted) return;
        presenceStarted = true;
        RefreshDiscordOptions();
        _ = RunDiscordPresence(presenceLifetime.Token, () => Volatile.Read(ref presenceOptions), id => new DiscordRpcClient(id));
    }

    void WakePresence()
    {
        try { presenceChanged.Release(); }
        catch (SemaphoreFullException) { } // One pending refresh already covers all changes.
    }

    void RefreshDiscordOptions()
    {
        var options = settings.Discord ?? new DiscordOptions();
        Volatile.Write(ref presenceOptions, options with
        {
            ContentPath = settings.ContentPath,
            LocalName = NormalizeLocalName(settings.LocalName),
            English = settings.Language == "EN",
            ApplicationId = string.IsNullOrWhiteSpace(options.ApplicationId) ? DefaultDiscordApplicationId : options.ApplicationId
        });
        WakePresence();
    }

    internal Task RunDiscordPresence(CancellationToken cancel, Func<DiscordOptions> readOptions,
        Func<string, DiscordRpcClient> createClient) => Task.Run(async () =>
    {
        DiscordRpcClient? client = null;
        string? applicationId = null;
        PresenceSnapshot? published = null;
        MinecraftInstallation.RunningGame? game = null;
        string? activity = null;
        long nextScan = 0;
        string? scannedPath = null;
        bool gameEnded = false;
        int readyGeneration = 0, sentGeneration = 0;
        try
        {
            while (!cancel.IsCancellationRequested)
            {
                var options = readOptions();
                bool enabled = options.Enabled && ValidDiscordId(options.ApplicationId);
                try
                {
                    var lastGame = game;
                    if (!enabled) { game = null; nextScan = 0; gameEnded = false; }
                    else if (Environment.TickCount64 >= nextScan || scannedPath != options.ContentPath)
                    {
                        nextScan = Environment.TickCount64 + 5000;
                        game = MinecraftInstallation.FindRunningGame(options.ContentPath,
                            scannedPath == options.ContentPath ? game : null);
                        scannedPath = options.ContentPath;
                        if (game != null) gameEnded = false;
                        else if (lastGame != null) gameEnded = true;
                        activity = game != null && options.ShowGameState ? GameActivity.Read(game.Pid, game.StartedUtc) : null;
                    }
                    if (!enabled || applicationId != options.ApplicationId)
                    {
                        if (client?.IsInitialized == true) client.ClearPresence();
                        client?.Dispose();
                        client = null;
                        published = null;
                        applicationId = options.ApplicationId;
                    }
                    if (enabled)
                    {
                        if (client == null)
                        {
                            Volatile.Write(ref readyGeneration, 0);
                            sentGeneration = 0;
                            client = createClient(options.ApplicationId);
                            client.SkipIdenticalPresence = false;
                            client.OnError += (_, _) => LogAction("Discord rejected a presence request.", "Discord etkinlik isteğini reddetti.");
                            client.OnReady += (_, _) => { Interlocked.Increment(ref readyGeneration); WakePresence(); };
                            client.OnPresenceUpdate += (_, _) => LogAction("Discord acknowledged a presence update.", "Discord etkinlik güncellemesini onayladı.");
                        }
                        if (!client.IsInitialized) client.Initialize();

                        var snapshot = MakePresence(options, game, activity, gameEnded);
                        int generation = Volatile.Read(ref readyGeneration);
                        if (client.IsInitialized && generation > 0 && (snapshot != published || generation != sentGeneration))
                        {
                            if (snapshot == null) client.ClearPresence();
                            else client.SetPresence(new RichPresence
                            {
                                Details = snapshot.Details,
                                State = snapshot.State,
                                Timestamps = snapshot.StartedUtc is { } started ? new Timestamps { Start = started } : null,
                                Assets = new Assets { LargeImageKey = snapshot.LargeImage, SmallImageKey = snapshot.SmallImage }
                            });
                            published = snapshot;
                            sentGeneration = generation;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    client?.Dispose();
                    client = null;
                    published = null;
                }
                if (enabled)
                    await presenceChanged.WaitAsync(TimeSpan.FromMilliseconds(
                        Math.Clamp(nextScan - Environment.TickCount64, 250, 5000)), cancel);
                else await presenceChanged.WaitAsync(cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            client?.Dispose();
        }
    });

    static bool ValidDiscordId(string value) => ulong.TryParse(value, System.Globalization.NumberStyles.None,
        System.Globalization.CultureInfo.InvariantCulture, out ulong id) && id > 0;

    internal sealed record PresenceSnapshot(string Details, string? State, DateTime? StartedUtc, string LargeImage, string SmallImage);

    internal static PresenceSnapshot? MakePresence(DiscordOptions options, MinecraftInstallation.RunningGame? game,
        string? activity, bool gameEnded)
    {
        string image = string.IsNullOrWhiteSpace(options.LargeImage) ? "bedrockloader" : options.LargeImage;
        bool en = options.English;
        if (!options.Enabled || (game == null && gameEnded)) return null;
        if (game == null) return new(en ? "Main Menu" : "Ana Menü", en ? "Idle 🌙" : "Boşta 🌙", null, image, options.SmallImage);
        string? state = options.ShowGameState ? ActivityText(activity, en) : null;
        var parts = new[] { state, options.LocalName };
        return new(options.ShowVersion && game.Version is { } version ? $"Minecraft {version}" : "Minecraft",
            GamePresenceFrame.Text(string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p))), 128),
            options.ShowTime ? game.StartedUtc : null, image, options.SmallImage);
    }

    internal static string? ActivityText(string? activity, bool english) => activity switch
    {
        GameActivity.Menu => english ? "In the main menu" : "Ana menüde",
        GameActivity.World => english ? "In their own world" : "Kendi dünyasında",
        GameActivity.Server => english ? "Playing on a server" : "Sunucuda oynuyor",
        GameActivity.Realm => english ? "Playing on a Realm" : "Realm’de oynuyor",
        GameActivity.Friend => english ? "In a friend’s world" : "Arkadaşının dünyasında",
        GameActivity.Lan => english ? "In a world on the local network" : "Yerel ağdaki bir dünyada",
        _ => null
    };

    PopupToggle[] MakeDiscordChoices(out Func<DiscordOptions> readChoices)
    {
        var options = settings.Discord ?? new DiscordOptions();
        var enabled = MakeChoice(T("Enable Rich Presence", "Rich Presence’ı etkinleştir"), options.Enabled);
        var state = MakeChoice(T("Share in-game activity", "Oyun durumunu paylaş"), options.ShowGameState);
        state.AccessibleDescription = T("Shows whether you are in the menu, your own world, a server or a Realm. Names and addresses are never shared.",
            "Menüde, kendi dünyanda, sunucuda veya Realm’de olduğunu gösterir. Adlar ve adresler paylaşılmaz.");
        var version = MakeChoice(T("Share Minecraft version", "Minecraft sürümünü paylaş"), options.ShowVersion);
        var time = MakeChoice(T("Share elapsed time", "Oyun süresini paylaş"), options.ShowTime);
        StyleChoiceRow(enabled, "discord");
        StyleChoiceRow(state, "display");
        StyleChoiceRow(version, "game");
        StyleChoiceRow(time, "status");
        void RefreshAvailability()
        {
            state.Enabled = version.Enabled = time.Enabled = enabled.Checked;
        }
        enabled.CheckedChanged += (_, _) => RefreshAvailability();
        RefreshAvailability();
        readChoices = () => options with { Enabled = enabled.Checked, ShowVersion = version.Checked, ShowTime = time.Checked,
            ShowGameState = state.Checked };
        return [enabled, state, version, time];
    }

    void ConfigureDiscordPresence()
    {
        var choices = MakeDiscordChoices(out var readChoices);
        using var dialog = MakeChoiceDialog("Discord Rich Presence",
            T("Choose what your friends see. World, server and Realm names are never shared.", "Arkadaşlarının ne göreceğini seç. Dünya, sunucu ve Realm adları paylaşılmaz."),
            choices, T("Save", "Kaydet"), headingIcon: "discord");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        settings.Discord = readChoices();
        SaveSettings();
        RefreshDiscordOptions();
    }

    internal sealed record DiscordOptions
    {
        public bool Enabled { get; init; } = true;
        public bool ShowVersion { get; init; } = true;
        public bool ShowTime { get; init; } = true;
        public bool ShowGameState { get; init; } = true;
        public string ApplicationId { get; init; } = DefaultDiscordApplicationId;
        public string LargeImage { get; init; } = "bedrockloader";
        public string SmallImage { get; init; } = "";
        [System.Text.Json.Serialization.JsonIgnore]
        public string ContentPath { get; init; } = "";
        [System.Text.Json.Serialization.JsonIgnore]
        public string LocalName { get; init; } = "";
        [System.Text.Json.Serialization.JsonIgnore]
        public bool English { get; init; }
    }
}
