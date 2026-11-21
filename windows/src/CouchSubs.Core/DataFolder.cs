// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Core;

/// <summary>
/// Uygulamanın kullanıcıya özel veri klasörü. Bu fork (Google Chirp dublajı) resmi CouchSubs'tan ayrı bir klasör kullanır
/// (%LOCALAPPDATA%\CouchSubs-Dublaj): fork'un ayarları (ör. yeni "Google" motoru) kurulu resmi uygulamanın
/// settings.json'unu bozmasın, iki uygulama birbirinin dosyalarına dokunmasın.
/// </summary>
public static class DataFolder
{
    public const string Name = "CouchSubs-Dublaj";
    /// <summary>Resmi uygulamanın klasör adı; ilk açılışta ayarlar buradan kopyalanır.</summary>
    public const string OfficialName = "CouchSubs";

    /// <summary>
    /// Uygulamanın yanındaki bu dosyanın ilk satırı veri klasörünün yoludur (mutlak ya da uygulama klasörüne göre).
    /// Neden: Windows, paketli bir uygulamanın (ör. Claude masaüstü) başlattığı süreçlerin %LOCALAPPDATA% yazılarını o
    /// paketin kendi klasörüne yönlendiriyor. Masaüstünden açılan uygulama ile oradan açılan aynı uygulama iki ayrı
    /// ayar/ses klasörü görüyordu (biri yerel sesle, öteki Pocket'le çalıştı). Klasör D:'de olunca ikisi de aynısını görür.
    /// </summary>
    public const string PointerFile = "veri-klasoru.txt";

    public static string Root { get; } =
        Resolve(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    public static string Official { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), OfficialName);

    /// <summary>Veri klasörü: <see cref="PointerFile"/> varsa onun gösterdiği yer, yoksa %LOCALAPPDATA%\CouchSubs-Dublaj.</summary>
    internal static string Resolve(string baseDirectory, string localAppData)
    {
        try
        {
            var pointer = Path.Combine(baseDirectory, PointerFile);
            if (File.Exists(pointer))
            {
                var line = File.ReadLines(pointer).Select(text => text.Trim()).FirstOrDefault(text => text.Length > 0 && !text.StartsWith('#'));
                if (line is not null) return Path.GetFullPath(Path.Combine(baseDirectory, Environment.ExpandEnvironmentVariables(line)));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return Path.Combine(localAppData, Name);
    }

    /// <summary>
    /// Fork ilk kez açılıyorsa resmi uygulamanın ayarları, şifreli anahtarları, geçmişi, paketleri ve modelleri kopyalanır;
    /// günlükler ve tarayıcı profilleri kopyalanmaz. Kopyalama yarıda kalırsa sonraki açılışta eksikler tamamlanır.
    /// </summary>
    public static void SeedFromOfficial() => Seed(Official, Root);

    internal static void Seed(string official, string root)
    {
        var marker = Path.Combine(root, ".seeded");
        if (File.Exists(marker) || !Directory.Exists(official)) return;
        Directory.CreateDirectory(root);
        foreach (var file in Directory.EnumerateFiles(official))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.Combine(root, name);
            if (!File.Exists(target)) File.Copy(file, target);
        }
        foreach (var directory in new[] { "models", "packs", "translations", "glossary", "cuda-12.8" })
            CopyDirectory(Path.Combine(official, directory), Path.Combine(root, directory));
        File.WriteAllText(marker, DateTime.UtcNow.ToString("O"));
    }

    private static void CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var destination = Path.Combine(target, Path.GetFileName(file));
            if (!File.Exists(destination) || new FileInfo(destination).Length != new FileInfo(file).Length)
                File.Copy(file, destination, overwrite: true);
        }
        foreach (var directory in Directory.EnumerateDirectories(source))
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
    }
}
