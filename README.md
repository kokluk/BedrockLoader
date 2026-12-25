<div align="center">

<img src="docs/logo.png" alt="BedrockLoader tilkisi" width="160">

# BedrockLoader

**Windows için Minecraft Bedrock başlatıcısı**

**[Son sürümü indir](https://github.com/kokluk/Bedrockloader/releases/latest)** · [Değişiklik geçmişi](CHANGELOG.md) · [Hata bildir](https://github.com/kokluk/Bedrockloader/issues/new)

Eski arayüzü mü istiyorsun? [v0.18.4'ü indir](https://github.com/kokluk/BedrockLoader/releases/tag/v0.18.4)

**Türkçe** | [English](README.en.md)

<img src="docs/screenshots/play-tr.png" alt="BedrockLoader ana ekranı">

</div>

BedrockLoader oyunu açar, modlarını, paketlerini, skinlerini, dünyalarını ve sunucularını tek pencerede toplar. Minecraft Preview ve [Cinnabar](https://github.com/cinnabar-mc/cinnabar) da aynı yerden açılır.

## Neler yapabilirsin?

| Bölüm | Özellikler |
| --- | --- |
| **Oyna** | Minecraft’ı, Minecraft Preview’i veya Cinnabar’ı başlat. Oyun kurulu değilse **Yükle** düğmesi Microsoft Store sayfasını açar. Klasör simgesi oyunun veri klasörünü gösterir. |
| **Modlar** | DLL modlarını sürükleyip bırak ya da dosya seçerek ekle. **Mod Merkezi**’nden birden fazla modu birlikte kur, aynı anda en fazla dört mod iner. |
| **Packler** | Kaynak ve davranış paketlerini kur, dışa aktar veya sil. |
| **Skinler** | Skinleri 3B önizle, favorilere ekle, düzenle ve Minecraft’a aktar. |
| **Dünyalar** | Dünyalarını gör, dışa aktar ve `.mcworld` dosyalarını içe aktar. |
| **Sunucular** | Sunucularını kaydet, gecikmelerini gör ve Minecraft’a ekle. |
| **Kaynak kullanımı** | Oyunun kullandığı işlemci ve belleği izle, istersen eşik aşılınca bildirim al. Bu sayfa **Özelleştirme ayarları**’ndan açılır. |

Paketler, dünyalar, skin paketleri ve Cinnabar shader’ları için **CurseForge** kataloğu launcher’ın içinde açılır. Bunun için kendi CurseForge API anahtarını girmen gerekir. Anahtar, Windows hesabın için şifrelenerek saklanır.

## Ekran görüntüleri

### Skin yöneticisi

Skini döndür, hareketlerini dene ve **Düzenle** ile üzerinde çiz.

![3B skin önizlemesi](docs/screenshots/skins-tr.png)

### Paketler

`.mcpack`, `.mcaddon` ve `.zip` dosyalarını pencereye bırakman yeterli.

![Kaynak ve davranış paketleri](docs/screenshots/packs-tr.png)

### Kayıtlar

Launcher’ın yaptıkları günlere ayrılır. Türüne göre süzebilir, arayabilir ve dışa aktarabilirsin.

![Günlere ayrılmış kayıtlar](docs/screenshots/logs-tr.png)

### Kurulum sihirbazı

İlk açılışta adını, simgeni, animasyonları, sesleri ve Discord paylaşımını beş kısa adımda seçersin.

![Kurulum sihirbazının ilk adımı](docs/screenshots/welcome-tr.png)

## Kurulum

Windows 10 veya 11 (x64) gerekir. Oyunu oynamak için Minecraft’a sahip olmalısın.

1. [Son sürüm sayfasını](https://github.com/kokluk/Bedrockloader/releases/latest) aç.
2. **Assets** bölümünden `BedrockLoader-Setup-…-x64.exe` dosyasını indir ve çalıştır.
3. Sihirbazdaki adımları tamamla.

.NET ayrıca kurulmaz, paketin içindedir. Yönetici izni de gerekmez. Kurulum dosyası dijital olarak imzalı olmadığı için Windows bir uyarı gösterebilir. İndirdiğin dosyayı aynı sayfadaki `SHA256SUMS` dosyasıyla karşılaştırabilirsin:

```powershell
Get-FileHash .\BedrockLoader-Setup-*-x64.exe -Algorithm SHA256
```

### Eski arayüze dönmek

Arayüz v0.19 ile baştan değişti. Eski görünümü tercih edersen önceki sürüm olan **[v0.18.4](https://github.com/kokluk/BedrockLoader/releases/tag/v0.18.4)** indirilebilir durumda kalıyor. Bu sürümde v0.19 ile gelen yenilikler ve düzeltmeler yoktur. Yeni sürüm önerisi görürsen eski arayüzde kalmak için güncellemeyi kurma.

## Mod kullanmak

1. **Oyna** sayfasındaki **Modloader** düğmesine bas. Dosyanın kaynağı ve kurulacağı yer gösterilir, indirme sen onaylayınca başlar.
2. **Modlar** sayfasından kendi DLL dosyalarını ekle ya da **Mod Merkezi**’ni aç.
3. Minecraft’ı yeniden başlat.

Mod Merkezi, listesini [bedrockmodsrepo](https://github.com/kokluk/bedrockmodsrepo) deposundaki `catalog.json` dosyasından okur. İndirilen her dosyanın boyutu ve SHA-256 değeri kurulmadan önce denetlenir. Modlar oyunun içinde kod çalıştırır, bu yüzden yalnızca güvendiğin modları kur.

## Cinnabar

Cinnabar, Rust ile yazılmış bağımsız bir Bedrock istemcisidir. Sol menüden seçince launcher onu indirir, doğrular ve günceller. **Kararlı** ve **Gecelik** kanalları arasında geçebilir, WASM modlarını ve shader’larını yönetebilirsin. Shader ve sunucu uyumluluğu Minecraft’tan farklı olabilir.

## Discord

Discord profilinde menüde mi, kendi dünyanda mı, sunucuda mı yoksa Realm’de mi olduğun görünebilir. Bunun için oyuna mod kurulmaz. Neyin paylaşılacağını **Ayarlar → Discord RPC** bölümünden seçersin. Dünya, sunucu ve Realm adları paylaşılmaz.

## Ayarlar ve yedekler

- **Özelleştirme ayarları:** Animasyonlar, tıklama sesi, sistem tepsisi, Windows ile başlatma ve launcher simgesi.
- **Yedekler:** Sol üstteki profil menüsündedir. Ayarlarını ve sunucularını tek dosyaya aktar. Tam yedeğe dünyaları, paketleri, modları, skinleri ve Cinnabar verilerini de ekleyebilirsin. Geri yüklerken var olan oyun dosyaları korunur.
- **Kurulum klasörleri:** **Gelişmiş ayarları göster** düğmesinin altındadır. Oyun ve veri klasörlerini aç. **Klasörü sil** seçeneği önce onay ister, çünkü veri klasörü silinirse dünyaların da gider.

Pencereyi kapattığında launcher varsayılan olarak sistem tepsisinde çalışmaya devam eder.

## Verilerin nerede?

| İçerik | Konum |
| --- | --- |
| Ayarlar, kayıtlar ve skin kütüphanesi | `%APPDATA%\BedrockLoader` |
| Yerel modlar | `%APPDATA%\Minecraft bedrock\mods` |

## Kaynak koddan derleme

Windows ve **.NET 10 SDK** gerekir:

```powershell
dotnet build .\KoklukBedrockModloader.csproj -c Release
```

Kurulum paketi için ayrıca **Inno Setup 6** gerekir:

```powershell
.\installer\build.ps1 -IsccPath 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
```

Kurulum dosyası `installer-output` klasörüne çıkar. Ayrıntılar [installer/README.md](installer/README.md) dosyasındadır.

Testler `tests` klasöründedir ve tek tek çalıştırılır:

```powershell
dotnet run --project .\tests\PackLibrary.Tests -c Release
```

## Lisans

[MIT Lisansı](LICENSE) · Proje sahibi Kokluk · Geliştirme ve test katkısı OpenAI Codex

BedrockLoader resmî bir Minecraft ürünü değildir, Mojang veya Microsoft ile bağlantısı yoktur. Minecraft, Microsoft’un ticari markasıdır. Launcher’daki Minecraft görselleri bilgisayarında kurulu oyundan okunur ve launcher ile birlikte dağıtılmaz.
