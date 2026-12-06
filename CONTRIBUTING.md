# ViceDub'a katkı

ViceDub bir Windows uygulamasıdır (C# / .NET), lisansı AGPL-3.0. Küçük ve tek konuya odaklı değişiklikler memnuniyetle karşılanır. Lütfen uygulamanın adını ve logosunu değiştirme, gerçek oyuncuların sesini klonlayan bir özellik ekleme. Programın bazı bölümlerinin telif bilgisi [NOTICE](NOTICE) dosyasındadır.

## Derleme ve test

.NET 10 SDK gerekir; WPF uygulamasının kendisi için Windows:

```
cd windows
dotnet build ViceDub.slnx -c Release
dotnet test ViceDub.slnx -c Release --no-build -m:1
```

Yerel kitaplık, ses çalışma ortamı ve CTranslate2 çalışma ortamı `.github/workflows/windows.yml` ile üretilir. Bunlar olmadan da derlenir ve birim testlerinin çoğu çalışır; `vicedub_native.dll` isteyen testler kendini atlar.

## Sürüm çıkarma

Kurulu uygulamalar `ilykrm7/ViceDub`'ın GitHub sürümlerine günde en çok bir kez bakar. Çalışan sürüm, derlemenin InformationalVersion değeridir; iş akışı bunu git etiketinden alır.

1. Commit'i `vX.Y.Z` diye etiketle ve etiketi gönder. `windows` iş akışı uygulamayı `-p:Version=X.Y.Z` ile derler (`v` atılır) ve `ViceDub-Setup.exe`'yi paketler.
2. Aynı iş `SHA256SUMS.txt` dosyasını (`<sha256>  ViceDub-Setup.exe`) yazar; sürüm işi `installer/*` dosyalarını (Velopack dosyaları dahil) o etikete yükler.
3. Eski kurulumlar **Yeni sürüm var: vX.Y.Z** gösterir. **Şimdi güncelle** kurulum dosyasını indirir, `SHA256SUMS.txt` ile doğrular, kurucuyu açar ve kapanır. Ayarlar, veri klasörü ve indirilen ses modelleri yerinde kalır (`%LOCALAPPDATA%\ViceDub` ya da `veri-klasoru.txt` ile seçilen klasör). **Sonra** bildirimi ertesi günkü denetime kadar gizler. Ayarlar › Genel denetimi kapatabilir.

Depo gizliyse ya da ağ yoksa denetim boş döner. Uygulamaya erişim anahtarı (token) koyma.

## GTA 6 sözlüğü

Çeviri iki gömülü sözlük, ardından `%LOCALAPPDATA%\ViceDub\glossary` klasörüne koyduğun `*.json` dosyalarını kullanır (sonraki dosya kazanır):

- `core/Sources/ViceDubCore/Resources/glossary-en-tr.json` — genel oyun terimleri. GTA'ya özgü adları buraya değil, aşağıdaki dosyaya ekle.
- `core/Sources/ViceDubCore/Resources/glossary-gta6.json` — GTA 6 adları ve rütbeleri.

Biçim (JSON, sondaki virgüle izin verilir):

```json
{
  "game": "Grand Theft Auto VI",
  "terms": { "Staff Sergeant": "Üstçavuş" },
  "keep": ["Jason", "Lucia"],
  "keepExact": ["Cal"],
  "phrases": { "toss a smoke": "throw a smoke grenade" },
  "lines": { "Reloading!": "Şarjör değiştiriyorum!" }
}
```

- `terms`: İngilizce bir kelimeyi ya da ifadeyi bütün olarak Türkçesiyle değiştirir. Büyük/küçük harf fark etmez, uzun ifade kazanır.
- `keep`: adı olduğu gibi bırakır (büyük/küçük harf fark etmez). Karakter ve yer adları için.
- `keepExact`: aynısı, ama yalnız harfler birebir aynıysa. Ad aynı zamanda sıradan bir kelimeyse bunu kullan.
- `phrases`: argoyu çeviriden *önce* düz İngilizceye çevirir. Anahtar bir düzenli ifadedir (regex).
- `lines`: hazır Türkçe satır. Model hiç çağrılmaz.

GTA 6 dosyasındaki rütbeler Türk Silahlı Kuvvetleri adlarıyla yazılır (`Staff Sergeant` → `Üstçavuş`). Sıradan İngilizcede de geçen tek kelimelik rütbe ekleme (`Captain`, `Major`, `General`); normal cümlelerin içinde de değiştirilir.

`%LOCALAPPDATA%\ViceDub\glossary` içindeki kişisel sözlük gömülü dosyaların önüne geçer; bir terimi PR açmadan deneyebilirsin.

## Bildirimler

Hata: hata şablonunu kullan ve `%LOCALAPPDATA%\ViceDub\` içindeki günlükleri ekle (`hata.log`, `altyazi.log`, `remoteplay.log`). Öneri: öneri şablonunu kullan. Bir bildirime Gemini anahtarı ya da PSN şifresi yapıştırma.
