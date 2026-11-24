# ViceDub

**PS5 oyunlarını Türkçe altyazı ve Türkçe yapay zekâ dublajıyla oynatan Windows uygulaması.** İlk hedef GTA 6.

Oyun PS5'te çalışır, görüntü PS Remote Play (ya da chiaki-ng) ile bilgisayara gelir. ViceDub bu pencerede İngilizce
altyazıyı okur, Türkçeye çevirir, oyunun üstünde gösterir ve konuşan karakterin sesiyle Türkçe seslendirir. Oyunun
kendi sesine (silah, müzik, efekt) dokunmaz; Türkçe ses üstüne eklenir. Oyun dosyalarına da dokunmaz, yalnız ekranı okur.

> Durum: beta. Kişisel bir projedir; destek garantisi yoktur. Sorun ve öneriler için GitHub'daki **Issues** sayfası.

## Neler yapar

- **Canlı altyazı:** Remote Play penceresindeki altyazıyı okur (PaddleOCR), oyunun üstünde ya da ayrı pencerede Türkçe gösterir.
- **Çeviri:** Gemini (ücretsiz anahtarla) ya da tamamen yerel çeviri (opus-mt, internetsiz). DeepL, OpenAI, Claude ve yerel yapay zekâ (Ollama / LM Studio) da seçilebilir.
- **Karakter sesleri:** Ana karakterler (Jason, Lucia, Cal) için seçilmiş Türkçe sesler. Yan karakterlere adına ve cinsiyetine uygun bir ses kendiliğinden ve kalıcı olarak verilir. Konuşan adı yoksa anlatıcı sesi.
- **Düşük gecikme:** Ses yerel olarak, ekran kartında üretilir (OmniVoice); cümle başına genelde 1 saniyenin altında.
- **Ek okuma alanları:** Görev yazıları, bildirimler ve oyundaki telefon mesajları da çevrilebilir.
- **Kadro, geçmiş, düzeltme:** Hangi karaktere hangi sesin verildiğini değiştir, yanlış çeviriyi düzelt; düzeltilen cümle bir daha hep öyle çıkar.

## Gereksinimler

- Windows 10 ya da 11 (64 bit)
- PS5 ve aynı ağda bu bilgisayarda **PS Remote Play** ya da [chiaki-ng](https://github.com/chiaki-ng/chiaki-ng): oyun bu bilgisayarın ekranında açık olmalı
- Oyunda **altyazı ve konuşan adı açık** (GTA 6: Ayarlar › Altyazılar)
- Türkçe ses için iki seçenek (kurulumda bilgisayarına göre sunulur):

| | Yüksek kalite (OmniVoice) | Hafif (Pocket) |
|---|---|---|
| Ekran kartı | NVIDIA **GTX 16xx, RTX 20xx ve üstü**, en az 4 GB | gerekmez |
| Sesler | Her karaktere kendi sesi (Jason, Lucia, Cal + 17 ses) | 6 ses, daha sade |
| İlk indirme | ~6,5 GB (bir kez) | 440 MB |
| Diskte | ~7 GB | ~0,5 GB |

GTX 9xx/10xx kartlar (ör. GTX 1060) yüksek kalite ses motorunu çalıştıramıyor; bu kartlarda hafif ses kullanılır.
Uygulamanın kendisi ve çeviri modeli için ayrıca ~1 GB yer gerekir.

## Kurulum

1. **[Releases](https://github.com/ilykrm7/ViceDub/releases)** sayfasından `ViceDub-Setup.exe`'yi indirip aç.
2. Windows mavi bir **"Windows kişisel bilgisayarınızı korudu"** penceresi gösterebilir. ViceDub yeni ve henüz dijital
   imzası olmayan bir uygulama olduğu için böyle olur: **Ek bilgi › Yine de çalıştır**'a bas. Dosya bu sayfadaki açık
   koddan GitHub'da derlenir; içinde ne olduğu herkesin görebileceği yerdedir.
3. İlk açılışta kurulum adım adım ilerler: oyun penceresi (Remote Play / chiaki-ng), çeviri, Türkçe ses, oyundaki ayarlar.
   Büyük indirme arkada sürer; bu sırada altyazı çalışır, ses hazır olunca kendiliğinden başlar.
4. GTA 6'yı Remote Play'de aç, ViceDub'da **Başlat**'a bas.

**Daha doğal çeviri (isteğe bağlı):** [Google AI Studio](https://aistudio.google.com/apikey)'dan ücretsiz bir Gemini
anahtarı alıp kurulumda ya da Ayarlar › Çeviri'de yapıştır. Günlük ücretsiz hak bitince yerel çeviri devam eder.
Anahtar yalnız senin bilgisayarında, Windows'un şifrelemesiyle saklanır.

**Kaldırma:** Windows Ayarlar › Uygulamalar › ViceDub › Kaldır. Ses motoru (~7 GB) da silinir.

## Kaynaktan derleme

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet test ViceDub.slnx -c Release --no-build -m:1
```

.NET 10 SDK gerekir. Yerel bileşenler (`couchsubs_native.dll`: chiaki-ng + FFmpeg, ses motoru, CTranslate2 çalışma
zamanı) `.github/workflows` altındaki iş akışıyla kaynaktan derlenir ve git'e girmez.

## Kökeni ve lisans

ViceDub, Sinan Yorulmaz'ın açık kaynaklı **[CouchSubs](https://github.com/yorulmazsinan/couchsubs)** projesinden
türetilmiştir (Based on CouchSubs by Sinan Yorulmaz, https://github.com/yorulmazsinan/couchsubs, modified since
2026-11-19). Remote Play okuma, yazı tanıma, çeviri hattı ve PS5 bağlantısı CouchSubs'tan gelir. ViceDub'da yeni olanlar:
arayüz ve ad, yerel OmniVoice dublajı ve ses sunucusu, karakter kadrosu ve ses atama, gecikme iyileştirmeleri, GTA 6'ya
özel ayarlar. Başka oyunların çeviri paketleri ViceDub'a dahil değildir.

- Kod: **GNU AGPL-3.0** ([LICENSE](LICENSE), [NOTICE](NOTICE)). Değiştirip dağıtırsan kaynak kodunu da aynı lisansla açman gerekir.
- Üçüncü taraf bileşenler: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) (CouchSubs'tan) ve [THIRD-PARTY-NOTICES-VICEDUB.md](THIRD-PARTY-NOTICES-VICEDUB.md) (ViceDub'ın eklediği).
- **Ses modeli:** OmniVoice modeli (k2-fsa) **CC-BY-NC 4.0** lisanslıdır: yalnız ticari olmayan kullanım. Model uygulamaya dahil değildir, ilk kurulumda Hugging Face'ten indirilir.

## Uyarı

ViceDub resmi bir ürün değildir; Rockstar Games, Take-Two Interactive ya da Sony Interactive Entertainment ile hiçbir
bağlantısı yoktur. "Grand Theft Auto" ve "GTA" Take-Two Interactive'in, "PlayStation" ve "PS5" Sony Interactive
Entertainment'ın ticari markalarıdır. Seslerin hepsi yapay olarak tasarlanmıştır; oyundaki seslendirme sanatçılarının
sesleri değildir.

---

## English

**ViceDub** plays PS5 games with live Turkish subtitles and Turkish AI dubbing on a Windows PC (first target: GTA 6).
It reads the English subtitles from the PS Remote Play or chiaki-ng window, translates them (Gemini or fully local
opus-mt) and voices each character with its own synthetic Turkish voice, generated locally on an NVIDIA GPU with
OmniVoice (Pocket TTS on the CPU otherwise). The game's own audio and files are never touched.

Requirements: Windows 10/11, PS5 with PS Remote Play or chiaki-ng on the same PC, in-game subtitles with speaker
names. High-quality voices need an NVIDIA GTX 16xx / RTX 20xx or newer with 4 GB+ VRAM (~6.5 GB one-time download,
~7 GB on disk); otherwise a light 440 MB voice pack is used. Windows SmartScreen may warn because the installer is not
code-signed yet: More info › Run anyway.

ViceDub is a modified version of [CouchSubs](https://github.com/yorulmazsinan/couchsubs) by Sinan Yorulmaz and is
licensed under the **GNU AGPL-3.0**. The OmniVoice model weights are **CC-BY-NC 4.0** (non-commercial) and are
downloaded on first use, not bundled. Not affiliated with Rockstar Games, Take-Two Interactive or Sony.
