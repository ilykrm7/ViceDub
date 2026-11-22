# ViceDub

Oyunları Türkçe altyazı ve Türkçe dublajla oynatan Windows uygulaması. Şimdilik hedef: PS5'te GTA 6, laptopta PS Remote Play.

- Remote Play penceresindeki altyazıyı okur, Türkçeye çevirir, oyunun üstünde gösterir.
- Her karakteri kendi Türkçe sesiyle seslendirir (yerel OmniVoice, ekran kartında; Jason, Lucia, Cal için seçilmiş sesler).
- Oyunun sesine dokunmaz; Türkçe ses üstüne eklenir.

## Kökeni ve lisans

ViceDub'ın arayüzü ve adı bu projeye aittir. Altyapısı (Remote Play okuma, yazı tanıma, çeviri hattı, PS5 bağlantısı)
açık kaynaklı [CouchSubs](https://github.com/yorulmazsinan/couchsubs) projesinden (`7c26025` ve sonrasındaki prototip
değişiklikleri) alınmıştır. Bu yüzden proje **AGPL-3.0** lisanslıdır: `LICENSE`, `NOTICE` ve `THIRD-PARTY-NOTICES.md`
olduğu gibi korunur, kaynak dosyalardaki telif başlıklarına dokunulmaz.

## Derleme

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet publish src/ViceDub.App -c Release -r win-x64 --self-contained -o ..\..\ViceDub
```

`windows/bundle` (ses motoru, CTranslate2, VC++ DLL'leri), `windows/native/bin` (couchsubs_native.dll) ve `windows/xbox-bridge/dist` git'e girmez.
