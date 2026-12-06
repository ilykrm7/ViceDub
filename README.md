# ViceDub

PS5'te GTA 6'yı **Türkçe altyazı ve Türkçe dublajla** oyna.

ViceDub, bilgisayarındaki PS Remote Play ya da chiaki-ng penceresinden İngilizce altyazıyı okur, Türkçeye çevirir, görüntünün üstüne yazar ve karakterlere göre ayrılmış yapay Türkçe seslerle seslendirir. Oyun dosyalarına dokunmaz. Silah, müzik ve efekt sesleri olduğu gibi kalır, Türkçe ses üstüne eklenir. Gecikme düşüktür (test bilgisayarında ortalama 0,97 saniye; bilgisayara göre değişir), ağız senkronu yoktur.

Tanıtım sayfası: **[kerimeksi.com/vicedub](https://kerimeksi.com/vicedub/)**

> Kişisel bir hobi projesidir, destek garantisi yoktur. Hata ve öneriler için [GitHub Issues](https://github.com/ilykrm7/ViceDub/issues).

## Gerekenler

| | |
|---|---|
| İşletim sistemi | Windows 10 ya da 11, 64 bit |
| Konsol | PS5. Oyun bu bilgisayarda **PS Remote Play** ya da [chiaki-ng](https://github.com/chiaki-ng/chiaki-ng) ile açık |
| Oyunda | **Altyazı ve konuşan adı açık** (GTA 6: Ayarlar › Altyazılar) |
| Çeviri | İnternetsiz çalışan yerel çeviri modeli ilk kurulumda bir kez iner. Ücretsiz bir [Gemini](https://aistudio.google.com/apikey) anahtarı isteğe bağlıdır, çeviriyi iyileştirir |
| Yüksek kalite ses | NVIDIA **GTX 16xx / RTX 20xx ve üstü**, en az **4 GB** ekran kartı belleği. Bir kez ~6,5 GB iner, diskte ~7 GB |
| Hafif ses | Ekran kartı gerekmez. 440 MB iner |
| Disk | Ses motoru dışında yaklaşık 1 GB |
| Ağ | PS5 ile aynı ağ. VPN çoğu zaman Remote Play'i bozar |

GTX 9xx ve 10xx kartlar (ör. GTX 1060) yüksek kalite ses motorunu çalıştıramaz. Bu bilgisayarlarda hafif ses kullanılır.

## Kurulum

1. [Releases](https://github.com/ilykrm7/ViceDub/releases) sayfasından `ViceDub-Setup.exe` dosyasını indir. İstersen dosyanın özetini `SHA256SUMS.txt` ile karşılaştır (PowerShell: `Get-FileHash ViceDub-Setup.exe -Algorithm SHA256`).
2. Aç. Windows "Bilgisayarınız korundu" derse **Ek bilgi › Yine de çalıştır**'a bas. Kurulum dosyası imzasızdır; bu depodaki koddan GitHub'da derlenir.
3. İlk kurulum adımlarını bitir (oyun penceresi, çeviri, Türkçe ses, oyundaki ayarlar). GTA 6'yı Remote Play'de aç ve ViceDub'da **Başlat**'a bas.

Ses hafif motorla başlar (Pocket, bir kez ~440 MB). Yüksek kalite ses isteğe bağlıdır: **Daha doğal ses – isteğe bağlı, ~6,5 GB**. Sen seçmezsen inmez. Altyazı her iki durumda da çalışır.

### Güncelleme

ViceDub günde en çok bir kez GitHub'daki yeni sürüme bakar. Yeni sürüm varsa **Yeni sürüm var: vX.Y.Z** yazar. **Şimdi güncelle** kurulum dosyasını indirir, `SHA256SUMS.txt` ile doğrular, kurucuyu açar ve kapanır. Ayarların ve indirdiğin sesler yerinde kalır. Kapatmak için: Ayarlar › Genel.

## Sık sorulanlar

**"Bilgisayarınız korundu" uyarısı.** Kurulum dosyası imzasız olduğu için Windows SmartScreen uyarır. **Ek bilgi › Yine de çalıştır**. İndirdiğin dosyanın özetini `SHA256SUMS.txt` ile karşılaştırabilirsin.

**Ses yok.** Hafif ses küçük indirmesi bitince konuşmaya başlar. Yüksek kalite ses isteğe bağlıdır, başlamak için gerekmez. Oyunda konuşma (diyalog) sesini kıs, müzik ve efekti bırak. İstersen Ayarlar › Dublaj'daki **Dublajda oyun sesini kıs** ile Türkçe cümle çalarken Remote Play sesini kısabilirsin (varsayılan kapalı). Ses motoru kurulamazsa sebebi Ayarlar › Dublaj'daki kurulum bölümünde yazar (disk, ağ, ekran kartı).

**Gecikme.** Türkçe ses altyazıdan kısa bir süre sonra gelir; test bilgisayarında (RTX 3060 Laptop) ortalama 0,97 saniye. Süre bilgisayara ve ağa göre değişir. Ağız senkronu yoktur. PS5'te ve bilgisayarda kablolu ağ, Wi-Fi'den daha sağlamdır.

**Gemini hakkı.** Ücretsiz anahtarın günlük ve dakikalık hakkı azdır. Hak bitince ekranda **Gemini hakkı doldu – yerel çeviri** yazar ve ViceDub yerel modelle devam eder. Gemini yeniden cevap verince yazı kalkar.

**Yalnız bazı satırlar çevriliyor.** Varsayılan olarak yalnız `Lucia: cümle` biçimindeki altyazılar çevrilip seslendirilir. Böylece menü, reklam ve arayüz yazıları Gemini hakkını harcamaz. Oyunda konuşan adını aç. Bu seçenek Ayarlar › Çeviri › **Yalnız konuşma satırları**'nda.

**Remote Play penceresi bulunamadı.** PS Remote Play'i ya da chiaki-ng'yi bu bilgisayarda açıp oyunu orada başlat. ViceDub bu modda PS5'e kendisi bağlanmaz.

**VPN.** VPN çoğu zaman Remote Play'i bozar (siyah ekran, bitmeyen yeniden bağlanma). Kapatıp yeniden dene. 6,5 GB'lık ses indirmesini de kesebilir; kurulum birkaç kez yeniden dener, sonra bağlantını kontrol etmeni ister.

**Gemini anahtarı geçersiz.** [Google AI Studio](https://aistudio.google.com/apikey)'dan yeni bir anahtar alıp Ayarlar › Çeviri'ye yapıştır. Anahtar yalnız bu bilgisayarda, Windows'un korumasıyla saklanır.

**Disk dolu.** Yüksek kalite ses motoru için yaklaşık 8 GB boş yer gerekir. Yer açıp yeniden **Kur**'a bas.

**Günlükler nerede?** `%LOCALAPPDATA%\ViceDub\` klasöründe: `hata.log` (çökmeler), `altyazi.log` (altyazı kararları), `remoteplay.log` (pencere ya da PS5 bağlantısı). Hata bildirirken bunları ekle.

## Bilinen sınırlar

- Kısa bir gecikme var (bilgisayara göre değişir), ağız senkronu yok.
- Oyunda konuşan adı açık olmalı. Kapalıysa ve "Yalnız konuşma satırları" açıksa (varsayılan) konuşmalar atlanır.
- Yazı tanıma bazen ortamdaki yazıları (tabela, ceket, kimlik kartı) da okur, bazıları hâlâ geçebilir.
- Gemini'nin ücretsiz hakkı bitebilir, yerel model daha zayıftır.
- Yüksek kalite ses için GTX 16 / RTX 20 nesli ya da daha yeni, en az 4 GB'lık bir NVIDIA kartı gerekir.
- Kurulum dosyası imzasızdır.
- Yalnız Windows; macOS ve Linux sürümü yok.
- Sesler tasarlanmış yapay seslerdir, oyuncuların sesi değildir.

## Lisans

ViceDub **GNU AGPL-3.0** lisanslıdır ([LICENSE](LICENSE)). Değiştirip dağıtırsan kaynak kodunu da aynı lisansla paylaşman gerekir. Telif ve değişiklik bilgileri [NOTICE](NOTICE) dosyasındadır.

- Üçüncü taraf bildirimleri: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md), [THIRD-PARTY-NOTICES-VICEDUB.md](THIRD-PARTY-NOTICES-VICEDUB.md).
- **OmniVoice modeli** (k2-fsa) ve onunla üretilip uygulamayla gelen **örnek karakter sesleri** **CC-BY-NC 4.0** lisanslıdır: yalnız ticari olmayan kullanım. Model kurulum dosyasında yoktur, ilk kullanımda Hugging Face'ten iner. Hafif ses (Pocket TTS) MIT lisanslıdır.

ViceDub; Rockstar Games, Take-Two Interactive ve Sony Interactive Entertainment ile bağlantılı değildir. "Grand Theft Auto" ve "GTA" Take-Two'nun, "PlayStation" ve "PS5" Sony'nin ticari markalarıdır. Sesler yapaydır, oyuncuların sesi değildir.

## Kaynaktan derleme

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet test ViceDub.slnx -c Release --no-build -m:1
```

.NET 10 SDK gerekir. Yerel kitaplık (`vicedub_native.dll`: chiaki-ng + FFmpeg), ses çalışma ortamı ve CTranslate2 çalışma ortamı `.github/workflows/windows.yml` ile üretilir, git'te yoktur. Ayrıntı: [CONTRIBUTING.md](CONTRIBUTING.md).
