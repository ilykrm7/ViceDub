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
- PS5 ve aynı ağda PS Remote Play ya da [chiaki-ng](https://github.com/chiaki-ng/chiaki-ng)
- Oyunda altyazı ve konuşan adı açık (GTA 6: Ayarlar › Altyazılar)
- **Dublaj için:** NVIDIA ekran kartı (en az 4 GB, tercihen 6 GB görüntü belleği). NVIDIA yoksa daha sade bir ses motoruna (Pocket TTS, işlemcide) geçilir.
- Ses motoru için yaklaşık 8 GB boş disk ve ilk kurulumda bir kez yaklaşık 6 GB indirme

## Kurulum

Kurulum dosyası hazırlanıyor. Hazır olunca **Releases** sayfasından `ViceDub-Setup.exe` indirilecek; ilk açılışta
sihirbaz PS5 bağlantısını, çeviri motorunu ve ses motorunun indirilmesini adım adım yapacak.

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

ViceDub is a modified version of [CouchSubs](https://github.com/yorulmazsinan/couchsubs) by Sinan Yorulmaz and is
licensed under the **GNU AGPL-3.0**. The OmniVoice model weights are **CC-BY-NC 4.0** (non-commercial) and are
downloaded on first use, not bundled. Not affiliated with Rockstar Games, Take-Two Interactive or Sony.
