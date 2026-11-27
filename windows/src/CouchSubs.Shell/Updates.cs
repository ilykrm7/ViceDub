// SPDX-License-Identifier: AGPL-3.0-only

using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace CouchSubs.Shell;

/// <summary>Uygulama güncellemesi (gerçekte Velopack, GitHub sürümlerinden).</summary>
public interface IUpdater
{
    /// <summary>Kurulum dosyasıyla kurulduysa kendini günceller; zip'ten açıldıysa yalnız sürüm sayfasını gösteririz.</summary>
    bool CanUpdateItself { get; }
    Uri DownloadPage { get; }
    /// <summary>Daha yeni sürüm varsa numarası, yoksa null.</summary>
    Task<string?> CheckAsync();
    /// <summary>İndirir, kurar ve uygulamayı yeniden başlatır.</summary>
    Task InstallAsync(IProgress<double> progress);
}

/// <summary>Sürüm numaraları: "0.1.0-beta.10" (anlamsal sürüm, ön sürüm parçaları sayıysa sayı olarak karşılaştırılır).</summary>
public static class AppVersion
{
    /// <summary>Derlemenin sürümü (CI etiketten verir: -p:Version=0.1.0-beta.10); "+commit" eki atılır.</summary>
    public static string Current(Assembly assembly) =>
        (assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0").Split('+')[0];

    public static bool IsNewer(string candidate, string current) => Compare(candidate, current) > 0;

    public static int Compare(string a, string b)
    {
        var (coreA, preA) = Split(a);
        var (coreB, preB) = Split(b);
        for (var i = 0; i < Math.Max(coreA.Length, coreB.Length); i++)
        {
            var x = i < coreA.Length ? coreA[i] : 0;
            var y = i < coreB.Length ? coreB[i] : 0;
            if (x != y) return x.CompareTo(y);
        }
        // Ön sürümü olmayan, ön sürümlüden yenidir (0.1.0 > 0.1.0-beta.9).
        if (preA.Length == 0 || preB.Length == 0) return preB.Length.CompareTo(preA.Length);
        for (var i = 0; i < Math.Max(preA.Length, preB.Length); i++)
        {
            if (i >= preA.Length) return -1;
            if (i >= preB.Length) return 1;
            var numberA = int.TryParse(preA[i], out var na);
            var numberB = int.TryParse(preB[i], out var nb);
            var result = numberA && numberB ? na.CompareTo(nb)
                : numberA ? -1 : numberB ? 1 : string.CompareOrdinal(preA[i], preB[i]);
            if (result != 0) return Math.Sign(result);
        }
        return 0;
    }

    private static (int[] Core, string[] Pre) Split(string version)
    {
        var text = version.Trim().TrimStart('v').Split('+')[0];
        var dash = text.IndexOf('-');
        var core = (dash < 0 ? text : text[..dash]).Split('.').Select(part => int.TryParse(part, out var n) ? n : 0).ToArray();
        var pre = dash < 0 ? [] : text[(dash + 1)..].Split('.');
        return (core, pre);
    }
}

/// <summary>GitHub sürümündeki kurulum dosyası ve SHA-256 listesi. Ağ yok; yalnız metin okunur.</summary>
public static class ReleaseFeed
{
    public const string InstallerName = "ViceDub-Setup.exe";
    public const string ChecksumName = "SHA256SUMS.txt";
    public static readonly TimeSpan CheckInterval = TimeSpan.FromDays(1);

    /// <summary>Otomatik denetim açık ve son bakış bir günden eskiyse true.</summary>
    public static bool Due(bool enabled, DateTimeOffset? lastCheck, DateTimeOffset now) =>
        enabled && (lastCheck is null || now - lastCheck >= CheckInterval);

    /// <summary>releases/latest gövdesi. Kurulum veya özet dosyası yoksa null.</summary>
    public static ReleaseOffer? ParseLatest(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("tag_name", out var tagElement)) return null;
        var tag = tagElement.GetString()?.Trim().TrimStart('v');
        if (string.IsNullOrWhiteSpace(tag) || !root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;
        string? setup = null, checksum = null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var urlElement) ? urlElement.GetString() : null;
            if (name is null || url is null) continue;
            if (name.Equals(InstallerName, StringComparison.OrdinalIgnoreCase)) setup = url;
            else if (name.Equals(ChecksumName, StringComparison.OrdinalIgnoreCase)) checksum = url;
        }
        return setup is null || checksum is null ? null : new ReleaseOffer(tag, setup, checksum);
    }
}

/// <param name="Version">Etiket, baştaki v olmadan.</param>
public sealed record ReleaseOffer(string Version, string SetupUrl, string ChecksumUrl);

/// <summary>SHA256SUMS.txt satırı: <c>&lt;hex&gt;  ViceDub-Setup.exe</c>.</summary>
public static class ReleaseChecksum
{
    public static string? HashFor(string sums, string fileName = ReleaseFeed.InstallerName)
    {
        foreach (var raw in sums.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2 && parts[^1].Equals(fileName, StringComparison.OrdinalIgnoreCase) && IsHex(parts[0]))
                return parts[0].ToLowerInvariant();
        }
        return null;
    }

    public static string Sha256(ReadOnlySpan<byte> content) =>
        Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();

    public static bool Matches(ReadOnlySpan<byte> content, string expectedHex) =>
        IsHex(expectedHex) && string.Equals(Sha256(content), expectedHex.Trim().ToLowerInvariant(), StringComparison.Ordinal);

    private static bool IsHex(string text) =>
        text.Length >= 64 && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}
