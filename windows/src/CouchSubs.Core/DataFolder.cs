// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Core;

/// <summary>
/// ViceDub'ın kullanıcıya özel veri klasörü (%LOCALAPPDATA%\ViceDub ya da <see cref="PointerFile"/>'ın gösterdiği yer).
/// CouchSubs'tan tamamen ayrıdır: onun klasörüne bakmaz, ayarlarını kopyalamaz.
/// </summary>
public static class DataFolder
{
    public const string Name = "ViceDub";

    /// <summary>
    /// Uygulamanın yanındaki bu dosyanın ilk satırı veri klasörünün yoludur (mutlak ya da uygulama klasörüne göre).
    /// Neden: Windows, paketli bir uygulamanın (ör. Claude masaüstü) başlattığı süreçlerin %LOCALAPPDATA% yazılarını o
    /// paketin kendi klasörüne yönlendiriyor. Masaüstünden açılan uygulama ile oradan açılan aynı uygulama iki ayrı
    /// ayar/ses klasörü görüyordu (biri yerel sesle, öteki Pocket'le çalıştı). Klasör D:'de olunca ikisi de aynısını görür.
    /// </summary>
    public const string PointerFile = "veri-klasoru.txt";

    public static string Root { get; } =
        Resolve(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>Veri klasörü: <see cref="PointerFile"/> varsa onun gösterdiği yer, yoksa %LOCALAPPDATA%\ViceDub.</summary>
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
}
