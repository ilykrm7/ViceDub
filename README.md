# ViceDub

Live Turkish subtitles + AI dubbing for GTA 6 on PS5 via Remote Play. It doesn't touch game files. Expect about 1–2 seconds of delay, and there is no lip sync.

ViceDub reads the English subtitles from the PS Remote Play or chiaki-ng window on this PC, translates them to Turkish, draws them over the picture, and speaks them with synthetic Turkish voices. The game's own audio (weapons, music, effects) is left alone. The game is never modified.

> Beta. This is a personal project with no support guarantee. Bugs and ideas go to GitHub Issues.

<!-- TODO: replace this block with a real demo. Do not commit a fake GIF. -->

**Demo:** TODO — short GIF or video of GTA 6 in Remote Play with Turkish subtitles and dubbing (about 15–30 seconds). Drop the file in the repo (or a release) and replace this note with `![ViceDub demo](docs/demo.gif)`.

<!-- TODO: real screenshots of the live page, the cast page, and the voice-engine install card. -->

**Screenshots:** TODO — live page, cast, and the voice-engine installer. Save them under `docs/` and link them here. Do not invent images.

## Requirements

| | |
|---|---|
| OS | Windows 10 or 11, 64-bit |
| Console | PS5, playing on this PC through **PS Remote Play** or [chiaki-ng](https://github.com/chiaki-ng/chiaki-ng) |
| In the game | Subtitles **and speaker names** on (GTA 6: Settings › Subtitles) |
| Translation | Works offline (local model). A free [Gemini](https://aistudio.google.com/apikey) key is optional and better |
| High-quality voices | NVIDIA **GTX 16xx / RTX 20xx or newer**, **4 GB** VRAM. One-time ~6.5 GB download, ~7 GB on disk |
| Light voices | No NVIDIA GPU required. 440 MB download (Pocket TTS) |
| Disk for the app | About 1 GB besides the voice engine |
| Network | Same network as the PS5. A VPN often breaks Remote Play |

GTX 9xx and 10xx cards (for example a GTX 1060) cannot run the high-quality engine. Those PCs get the light voices. The 4 GB figure is the same check the installer uses (`nvidia-smi` memory).

## Quick start

1. Download `ViceDub-Setup.exe` from [Releases](https://github.com/ilykrm7/ViceDub/releases). Check `SHA256SUMS.txt` if you want (`Get-FileHash ViceDub-Setup.exe -Algorithm SHA256`).
2. Open it. If Windows SmartScreen says it protected your PC, choose **More info › Run anyway**. The build is not code-signed yet; it is compiled from this repo on GitHub.
3. Follow the first-run steps (Remote Play window, translation, Turkish voice, in-game subtitle settings), start GTA 6 in Remote Play, and press **Başlat** in ViceDub.

Speech starts on the light CPU voice (Pocket, about 440 MB, once). The high-quality engine is optional: **Daha doğal ses – isteğe bağlı, ~6,5 GB**. It is not downloaded on first launch unless you choose it. Subtitles work either way.

Once the repository is public, ViceDub checks GitHub Releases at most once a day. A newer version shows **Yeni sürüm var: vX.Y.Z**. Updating downloads `ViceDub-Setup.exe`, checks `SHA256SUMS.txt`, starts the installer, and quits. Your settings and voice downloads are not replaced. Turn the check off under Settings › Genel. See [CONTRIBUTING.md](CONTRIBUTING.md) for how a tag becomes that release.

## FAQ and troubleshooting

**SmartScreen / "Windows protected your PC".** The installer is unsigned. More info › Run anyway. Compare the SHA-256 in `SHA256SUMS.txt` with the file you downloaded.

**No audio.** The light voice (Pocket) is the default and should speak as soon as its small download finishes. High-quality voices are optional (NVIDIA, 4 GB VRAM, ~6.5 GB) and are not required to start. Turn the game's dialogue volume down and leave music and effects up. While a Turkish line plays, Remote Play / chiaki can be ducked (Settings, on by default). If install fails, the message on the voice card is the reason (disk space, network, GPU).

**Delay.** Translation plus speech is about 1–2 seconds behind the picture. There is no lip sync. Wired Ethernet on the PS5 and the PC is steadier than Wi-Fi.

**Gemini quota.** A free key has a small daily and per-minute allowance. When it runs out, ViceDub shows **Gemini hakkı doldu – yerel çeviri** and keeps going with the local model. The badge goes away when Gemini answers again. Lines that are not `Speaker: sentence` are not sent to Gemini.

**Only some lines are translated.** By default only subtitles shaped like `Lucia: sentence` are translated and dubbed, so menus, ads, and UI text do not spend Gemini quota. Turn speaker names on in the game. The switch is Settings › Translation › "Yalnız konuşma satırları".

**Remote Play window not found.** Open PS Remote Play or chiaki-ng on this PC and start the game there. ViceDub does not connect to the PS5 itself in this mode.

**VPN.** A VPN often breaks Remote Play (black picture, endless reconnect). Turn it off and try again. It can also stall the 6.5 GB voice download; the installer retries a few times, then asks you to check the connection.

**Wired vs Wi-Fi.** Wired is the better picture and the fewer dropped frames. Wi-Fi works; packet loss shows up as a stall, then a reconnect.

**Invalid Gemini key.** Paste a new key from [Google AI Studio](https://aistudio.google.com/apikey) under Settings › Translation. The key stays on this PC, protected by Windows.

**Disk full.** The high-quality voice engine needs about 8 GB free. Free that space and press install again.

**Where are the logs?** `%LOCALAPPDATA%\ViceDub\` — `hata.log` (crashes), `altyazi.log` (subtitle decisions), `remoteplay.log` (the window or the PS5 session). Attach them to a bug report.

## ViceDub vs CouchSubs

ViceDub is a Windows fork of [CouchSubs](https://github.com/yorulmazsinan/couchsubs) by Sinan Yorulmaz (© 2026, AGPL-3.0). CouchSubs is the upstream project: it reads a console picture, OCRs subtitles, and translates them for a TV or a window, with a much wider set of games and platforms.

ViceDub keeps that pipeline and narrows it. It is aimed at GTA 6 on a PS5, played through Remote Play or chiaki-ng on the same PC, with Turkish subtitles and Turkish speech. It does not ship other games' translation packs, and it does not upload lines to CouchSubs' shared pool. Thank you to CouchSubs for the reader, the translators, and the years of subtitle-timing work this stands on.

## Known limitations

- About 1–2 seconds of delay. Mouths are not synced.
- Speaker names in the game should be on. Without them, dialogue is skipped when "only speaker lines" is enabled (the default).
- OCR misreads scenery, jackets, and ID cards. Some of that still gets through.
- Gemini's free tier runs out. The local model is weaker.
- High-quality voices need a 4 GB NVIDIA GPU from the GTX 16 / RTX 20 generation or newer. GTX 10-series cards are not supported by the CUDA build we install.
- The installer is not code-signed.
- No macOS or Linux build.
- Voices are designed synthetic voices. They are not the actors.

## License

ViceDub is **GNU AGPL-3.0** ([LICENSE](LICENSE)). If you distribute a modified version, you share the source under the same license. ViceDub is built on CouchSubs (© 2026 Sinan Yorulmaz, AGPL-3.0) and has been modified since 2026-11-19 ([NOTICE](NOTICE)).

- Third-party notices: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [THIRD-PARTY-NOTICES-VICEDUB.md](THIRD-PARTY-NOTICES-VICEDUB.md).
- **OmniVoice model and the bundled reference voices** (k2-fsa) are **CC-BY-NC 4.0**: non-commercial use only. They are not inside the installer; the model is downloaded from Hugging Face on first use. Pocket TTS, used when there is no suitable GPU, is MIT.

ViceDub is not affiliated with Rockstar Games, Take-Two Interactive, or Sony Interactive Entertainment. "Grand Theft Auto" and "GTA" are trademarks of Take-Two. "PlayStation" and "PS5" are trademarks of Sony. The voices are synthetic. They are not the actors' voices.

## Build from source

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet test ViceDub.slnx -c Release --no-build -m:1
```

.NET 10 SDK. The native library (`couchsubs_native.dll`: chiaki-ng + FFmpeg), the voice runtime, and the CTranslate2 runtime are produced by `.github/workflows/windows.yml` and are not in git.

---

## Türkçe

**ViceDub**, PS5'te GTA 6 oynarken Remote Play penceresinden canlı Türkçe altyazı ve yapay zekâ dublajı yapar. Oyun dosyalarına dokunmaz. Gecikme yaklaşık 1–2 saniyedir; ağız senkronu yoktur.

Oyun PS5'te çalışır, görüntü PS Remote Play ya da chiaki-ng ile bu bilgisayara gelir. ViceDub İngilizce altyazıyı okur, Türkçeye çevirir, görüntünün üstüne yazar ve sentetik bir Türkçe sesle okur. Silah, müzik ve efekt sesine karışmaz.

### Gerekenler

- Windows 10 veya 11 (64 bit), PS5, bu bilgisayarda **PS Remote Play** ya da [chiaki-ng](https://github.com/chiaki-ng/chiaki-ng)
- Oyunda **altyazı ve konuşan adı açık** (GTA 6: Ayarlar › Altyazılar)
- Yüksek kalite ses: NVIDIA **GTX 16xx / RTX 20xx ve üstü**, **4 GB** ekran kartı belleği. Bir kez ~6,5 GB iner, diskte ~7 GB
- Ekran kartı yoksa veya kart eskiyse hafif ses (440 MB)
- VPN çoğu zaman Remote Play'i bozar; kapalı olsun

### Üç adım

1. [Releases](https://github.com/ilykrm7/ViceDub/releases) sayfasından `ViceDub-Setup.exe` indir. İstersen `SHA256SUMS.txt` ile özeti karşılaştır.
2. Aç. Windows "kişisel bilgisayarınızı korudu" derse **Ek bilgi › Yine de çalıştır**. Kurulum henüz imzasız; dosya bu depodaki koddan GitHub'da derlenir.
3. İlk kurulumu bitir, GTA 6'yı Remote Play'de aç, ViceDub'da **Başlat**'a bas. Ses hafif motorla (Pocket) başlar. **Daha doğal ses – isteğe bağlı, ~6,5 GB** ilk açılışta inmez; istersen sonra indirirsin.

Depo herkese açık olunca ViceDub günde bir kez yeni sürüme bakar. **Şimdi güncelle** kurulum dosyasını indirir, SHA-256 ile doğrular, kurucuyu açar ve çıkar. Ayarların ve ses modellerin yerinde kalır. Kapatmak için: Ayarlar › Genel.

### Sık sorular

- **Ses yok.** Oyunda konuşma sesini kıs, müzik ve efekti bırak. Yüksek kalite için 4 GB NVIDIA ve ~6,5 GB indirme gerekir.
- **Gecikme.** Çeviri ve ses yaklaşık 1–2 saniye geriden gelir. Ağız senkronu yok. Kablolu ağ, Wi-Fi'den sağlamdır.
- **Gemini hakkı.** Ücretsiz anahtar bitince ekranda **Gemini hakkı doldu – yerel çeviri** yazar; yerel model devam eder. Gemini yine cevap verince yazı kalkar. `Konuşan: cümle` biçiminde olmayan yazı (menü, reklam, arayüz) Gemini'ye gitmez.
- **Remote Play penceresi yok.** PS Remote Play ya da chiaki-ng'yi bu bilgisayarda açıp oyunu başlat.
- **VPN.** Remote Play'i ve büyük indirmeyi kesebilir. Kapatıp yeniden dene.
- **Anahtar geçersiz.** [Google AI Studio](https://aistudio.google.com/apikey)'dan yeni anahtarı Ayarlar › Çeviri'ye yapıştır. Anahtar yalnız bu bilgisayarda durur.
- **Disk dolu.** Ses motoru için yaklaşık 8 GB boş yer aç.
- **Günlük.** `%LOCALAPPDATA%\ViceDub\` altındaki `hata.log`, `altyazi.log`, `remoteplay.log`. Hata bildirirken bunları ekle.

### ViceDub ve CouchSubs

ViceDub, Sinan Yorulmaz'ın [CouchSubs](https://github.com/yorulmazsinan/couchsubs) projesinin (© 2026, AGPL-3.0) Windows çatallamasıdır. CouchSubs altyazı okuma ve çeviri hattının aslıdır; birçok oyun ve platform için yazılmıştır. ViceDub o hattı GTA 6, PS5 Remote Play ve Türkçe sese indirger. Başka oyunların çeviri paketlerini taşımaz, satırları ortak havuza göndermez. Okuyucu, çevirmenler ve zamanlama için CouchSubs'a teşekkürler.

### Lisans

**GNU AGPL-3.0.** Değiştirip dağıtırsan kaynağı da aynı lisansla açarsın. Ayrıntı İngilizce bölümde ve [NOTICE](NOTICE) dosyasında. OmniVoice modeli ve örnek sesler **CC-BY-NC 4.0** (ticari kullanım yok); model ilk kurulumda iner, kuruluma gömülü değildir.

ViceDub; Rockstar Games, Take-Two veya Sony ile bağlantılı değildir. Sesler yapaydır, oyunculardan alınmış değildir.
