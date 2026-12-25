<div align="center">

<img src="docs/logo.png" alt="The BedrockLoader fox" width="160">

# BedrockLoader

**A Minecraft Bedrock launcher for Windows**

**[Download the latest release](https://github.com/kokluk/Bedrockloader/releases/latest)** · [Changelog](CHANGELOG.md) · [Report a bug](https://github.com/kokluk/Bedrockloader/issues/new)

Prefer the old interface? [Download v0.18.4](https://github.com/kokluk/BedrockLoader/releases/tag/v0.18.4)

[Türkçe](README.md) | **English**

<img src="docs/screenshots/play-en.png" alt="BedrockLoader home screen">

</div>

BedrockLoader starts the game and keeps your mods, packs, skins, worlds and servers in one window. Minecraft Preview and [Cinnabar](https://github.com/cinnabar-mc/cinnabar) start from the same place.

## What can you do?

| Section | Features |
| --- | --- |
| **Play** | Start Minecraft, Minecraft Preview or Cinnabar. If the game is not installed, **Install** opens its Microsoft Store page. The folder icon shows the game’s data folder. |
| **Mods** | Drop DLL mods into the window or choose them as files. Install several mods together from the **Mod Center**, up to four are downloaded at once. |
| **Packs** | Install, export or delete resource and behavior packs. |
| **Skins** | Preview skins in 3D, mark favorites, edit them and send them to Minecraft. |
| **Worlds** | See and export your worlds, and import `.mcworld` files. |
| **Servers** | Save your servers, see their latency and add them to Minecraft. |
| **Resource usage** | Watch how much processor and memory the game uses, with optional alerts. Turn this page on in **Customization settings**. |

The **CurseForge** catalog for packs, worlds, skin packs and Cinnabar shaders opens inside the launcher. It needs your own CurseForge API key, which is stored encrypted for your Windows account.

## Screenshots

### Skin manager

Turn the skin around, try its motions and draw on it with **Edit**.

![3D skin preview](docs/screenshots/skins-en.png)

### Packs

Just drop `.mcpack`, `.mcaddon` and `.zip` files into the window.

![Resource and behavior packs](docs/screenshots/packs-en.png)

### Logs

What the launcher did, grouped by day. Filter by kind, search and export.

![Logs grouped by day](docs/screenshots/logs-en.png)

### Setup wizard

On first start you choose your name, icon, animations, sounds and Discord sharing in five short steps.

![First step of the setup wizard](docs/screenshots/welcome-en.png)

## Installation

You need Windows 10 or 11 (x64). You must own Minecraft to play it.

1. Open the [latest release](https://github.com/kokluk/Bedrockloader/releases/latest).
2. Download `BedrockLoader-Setup-…-x64.exe` from **Assets** and run it.
3. Complete the steps of the wizard.

.NET is included, and administrator rights are not needed. The installer is not digitally signed, so Windows may show a warning. You can compare the file with `SHA256SUMS` on the same page:

```powershell
Get-FileHash .\BedrockLoader-Setup-*-x64.exe -Algorithm SHA256
```

### Going back to the old interface

The interface changed completely in v0.19. If you prefer the old look, the previous version, **[v0.18.4](https://github.com/kokluk/BedrockLoader/releases/tag/v0.18.4)**, stays available. It does not have the new features and fixes of v0.19. If you are offered a new version, do not install it if you want to keep the old interface.

## Using mods

1. Press **Modloader** on the **Play** page. It shows where the file comes from and where it goes, and downloads only after you agree.
2. Add your own DLL files on the **Mods** page, or open the **Mod Center**.
3. Restart Minecraft.

The Mod Center reads its list from `catalog.json` in [bedrockmodsrepo](https://github.com/kokluk/bedrockmodsrepo). The size and SHA-256 of every download are checked before it is installed. Mods run code inside the game, so install only mods you trust.

## Cinnabar

Cinnabar is an independent Bedrock client written in Rust. Choose it in the left menu and the launcher downloads, verifies and updates it. You can switch between the **Stable** and **Nightly** channels and manage WASM mods and shaders. Shader and server compatibility may differ from Minecraft.

## Discord

Your Discord profile can show whether you are in the menu, your own world, a server or a Realm. No mod is added to the game for this. Choose what is shared in **Settings → Discord RPC**. World, server and Realm names are never shared.

## Settings and backups

- **Customization settings:** Animations, click sound, system tray, starting with Windows and the launcher icon.
- **Backups:** In the profile menu at the top left. Save your settings and servers to one file. A full backup can also include worlds, packs, mods, skins and Cinnabar data. Restoring keeps existing game files.
- **Installation folders:** Under **Show advanced settings**. Open the game and data folders. **Delete folder** asks first, because deleting the data folder also deletes your worlds.

When you close the window, the launcher keeps running in the system tray by default.

## Where is your data?

| Content | Location |
| --- | --- |
| Settings, logs and the skin library | `%APPDATA%\BedrockLoader` |
| Local mods | `%APPDATA%\Minecraft bedrock\mods` |

## Build from source

You need Windows and the **.NET 10 SDK**:

```powershell
dotnet build .\KoklukBedrockModloader.csproj -c Release
```

The installer also needs **Inno Setup 6**:

```powershell
.\installer\build.ps1 -IsccPath 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

The installer is written to `installer-output`. See [installer/README.md](installer/README.md) (Turkish) for details.

The tests are in the `tests` folder and run one at a time:

```powershell
dotnet run --project .\tests\PackLibrary.Tests -c Release
```

## License

[MIT License](LICENSE) · Project by Kokluk · Development and testing contributions by OpenAI Codex

BedrockLoader is not an official Minecraft product and is not connected to Mojang or Microsoft. Minecraft is a trademark of Microsoft. The Minecraft pictures in the launcher are read from the game installed on your PC and are not distributed with it.
