// SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using CouchSubs.Core;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Yerel ses motorunu (OmniVoice) kullanıcının bilgisayarına kurar: uygulamayla gelen uv, Python'u, PyTorch'u (CUDA) ve
/// resmi <c>omnivoice</c> paketini sabit sürümlerle bir sanal ortama kurar, modeli Hugging Face'ten indirir, yerini
/// <see cref="LocalDubbingModel.ConfigFile"/>'a yazar. Yalnız yeterli belleği olan NVIDIA ekran kartında sunulur
/// (işlemcide cümle başına saniyeler sürer).
/// </summary>
internal static class VoiceEngineInstaller
{
    /// <summary>Modelin sınanmış sürümü (k2-fsa/OmniVoice, CC-BY-NC 4.0).</summary>
    public const string ModelRepository = "k2-fsa/OmniVoice";
    public const string ModelRevision = "c5fdb5ccb189668d56333f77ba2629f4cd7535f4";
    public const string PythonVersion = "3.11";
    /// <summary>
    /// Yüksek kalite ses için en az 4 GB görüntü belleği (nvidia-smi memory.total, MB). README ile aynı eşik.
    /// OmniVoice ölçümde en çok 2 GB kullandı; Remote Play ve yazı tanıma da pay ister, 4 GB'ın altı yetmez.
    /// </summary>
    public const int MinimumGpuMemoryMb = 4096;

    /// <summary>İndirilecek toplam (PyTorch ve paketler ~3,3 GB sıkıştırılmış, model 3,27 GB): kullanıcıya gösterilen sayı.</summary>
    public const long DownloadBytes = 6_500_000_000;
    // İlerleme için klasörlerin kurulum sonundaki boyutu: açılmış paketler (uv önbelleği) ve model.
    private const long PackagesBytes = 5_070_000_000;
    private const long ModelBytes = 3_270_000_000;

    /// <summary>
    /// PyTorch 2.10 (CUDA 12.8) yalnız Volta ve sonrasını (işlem yeteneği 7.0+: GTX 16xx, RTX 20xx ve üstü) destekliyor;
    /// GTX 9xx/10xx'te kurulum 6,5 GB indirip çalışmazdı.
    /// </summary>
    public const double MinimumComputeCapability = 7.0;
    /// <summary>CUDA 12 en az 528 sürümlü Windows sürücüsü ister.</summary>
    public const int MinimumDriverMajor = 528;

    public static string Uv => Path.Combine(AppContext.BaseDirectory, "uv", "uv.exe");
    private static string Requirements(string name) => Path.Combine(AppContext.BaseDirectory, "omnivoice", name);

    private static readonly Lazy<GpuInfo?> gpu = new(FindNvidiaGpu);
    public static GpuInfo? Gpu => gpu.Value;

    /// <summary>Kurulum bu bilgisayarda sunulabilir mi: kurulum araçları uygulamayla gelmiş ve ekran kartı uygun.</summary>
    public static bool CanInstall => File.Exists(Uv) && File.Exists(Requirements("requirements.txt")) && Unsupported is null;

    /// <summary>Ekran kartı neden uygun değil (kullanıcıya gösterilir); uygunsa null.</summary>
    public static string? Unsupported => Gpu switch
    {
        null => "NVIDIA ekran kartı bulunamadı",
        { ComputeCapability: null } => $"{Gpu.Name}: NVIDIA sürücüsü çok eski, güncelleyince kurulabilir",
        { ComputeCapability: < MinimumComputeCapability } => $"{Gpu.Name} bu ses motoru için eski (GTX 16xx, RTX 20xx ve üstü gerekir)",
        { MemoryMb: < MinimumGpuMemoryMb } => $"{Gpu.Name}: ekran kartı belleği yetersiz ({Gpu.MemoryMb / 1024.0:0.#} GB, en az 4 GB gerekir)",
        { DriverMajor: < MinimumDriverMajor } => $"{Gpu.Name}: NVIDIA sürücüsü eski ({Gpu.DriverVersion}), güncelleyince kurulabilir",
        _ => null,
    };

    /// <summary>
    /// Ses motorunun klasörü. Python araçları (uv, torch, CTranslate2) Türkçe karakterli yolları açamıyor; veri
    /// klasörünün yolunda ASCII dışı bir karakter varsa herkesin yazabildiği C:\ProgramData altı kullanılır.
    /// </summary>
    public static string Root
    {
        get
        {
            var preferred = Path.Combine(AppPaths.Data, "ses-motoru");
            if (preferred.All(c => c < 128)) return preferred;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "ViceDub", "ses-motoru");
        }
    }

    /// <param name="ComputeCapability">İşlem yeteneği (RTX 3060: 8.6); çok eski sürücü bu alanı vermez, o zaman null.</param>
    public sealed record GpuInfo(string Name, int MemoryMb, double? ComputeCapability = null, string? DriverVersion = null)
    {
        public int DriverMajor => int.TryParse(DriverVersion?.Split('.')[0], out var major) ? major : 0;
    }

    /// <summary>NVIDIA sürücüsüyle gelen nvidia-smi'den en çok belleği olan ekran kartı; NVIDIA yoksa null.</summary>
    private static GpuInfo? FindNvidiaGpu()
    {
        var smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!File.Exists(smi)) return null;
        // compute_cap alanını eski sürücüler tanımaz (sorgu bütünüyle hata verir): o zaman yalnız ad ve bellek sorulur.
        return ParseGpus(Query(smi, "name,memory.total,compute_cap,driver_version")) ?? ParseGpus(Query(smi, "name,memory.total"));
    }

    private static string? Query(string smi, string fields)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(smi, $"--query-gpu={fields} --format=csv,noheader,nounits")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000)) { process.Kill(); return null; }
            return process.ExitCode == 0 ? output : null;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>"NVIDIA GeForce RTX 3060 Laptop GPU, 6144, 8.6, 610.62" satırları (ad virgül içerebilir: alanlar sondan okunur).</summary>
    internal static GpuInfo? ParseGpus(string? output)
    {
        if (output is null) return null;
        GpuInfo? best = null;
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(',').Select(part => part.Trim()).ToList();
            GpuInfo? card = null;
            if (parts.Count >= 4 && int.TryParse(parts[^3], out var memory4)
                && double.TryParse(parts[^2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var capability))
                card = new GpuInfo(string.Join(", ", parts[..^3]), memory4, capability, parts[^1]);
            else if (parts.Count >= 2 && int.TryParse(parts[^1], out var memory2))
                card = new GpuInfo(string.Join(", ", parts[..^1]), memory2);
            if (card is not null && (best is null || card.MemoryMb > best.MemoryMb)) best = card;
        }
        return best;
    }

    /// <summary>Kurar ve ayar dosyasını yazar. Hata olursa IOException (Türkçe sebep), vazgeçilirse OperationCanceledException.</summary>
    public static async Task InstallAsync(string configFile, IProgress<double> progress, CancellationToken cancellationToken)
    {
        var root = Root;
        var venv = Path.Combine(root, "venv");
        var python = Path.Combine(venv, "Scripts", "python.exe");
        // Geliştirici denemesi için var olan önbellekler verilebilir (yeniden indirmesin); verilen önbellek silinmez.
        var sharedCache = Environment.GetEnvironmentVariable("VICEDUB_UV_CACHE");
        var cache = sharedCache ?? Path.Combine(root, "uv-cache");
        var hfHome = Environment.GetEnvironmentVariable("VICEDUB_HF_HOME") ?? Path.Combine(root, "hf");
        try
        {
            Directory.CreateDirectory(root);
        }
        catch (UnauthorizedAccessException)
        {
            throw new IOException($"Ses motoru klasörü oluşturulamadı: {root}");
        }
        var log = Path.Combine(root, "kurulum.log");
        var environment = new Dictionary<string, string>
        {
            ["UV_CACHE_DIR"] = cache,
            ["UV_PYTHON_INSTALL_DIR"] = Path.Combine(root, "python"),
            ["UV_PYTHON_PREFERENCE"] = "only-managed",
            ["UV_NO_PROGRESS"] = "1",
            ["HF_HOME"] = hfHome,
            ["HF_HUB_DISABLE_TELEMETRY"] = "1",
            ["PYTHONIOENCODING"] = "utf-8",
        };
        var free = FreeBytes(root);
        if (free is < 8L * 1024 * 1024 * 1024)
            throw new IOException("Diskte yer kalmadı: ses motoru için yaklaşık 8 GB boş alan açıp yeniden dene.");
        SubtitleLog.Write($"Ses motoru kuruluyor: {root} ({Gpu?.Name}, {Gpu?.MemoryMb} MB)");
        var started = Stopwatch.StartNew();
        VoiceInstallStatus.Current = null;

        // İlerleme: indirilen paketler (uv önbelleği) ve model (hf) klasörlerinin büyümesi.
        long before = sharedCache is null ? 0 : FolderBytes(cache), modelBefore = FolderBytes(hfHome);
        const long expected = PackagesBytes + ModelBytes;
        using var timer = new Timer(_ =>
        {
            var done = Math.Max(0, FolderBytes(cache) - before) + Math.Max(0, FolderBytes(hfHome) - modelBefore);
            var fraction = Math.Min(0.99, (double)done / expected);
            var remaining = (long)(DownloadBytes * (1 - fraction));
            TimeSpan? eta = fraction >= 0.02 && started.Elapsed.TotalSeconds >= 3
                ? TimeSpan.FromSeconds(started.Elapsed.TotalSeconds * (1 - fraction) / fraction)
                : null;
            VoiceInstallStatus.Current = new VoiceInstallStatus(fraction, remaining, eta);
            progress.Report(fraction);
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

        if (!File.Exists(python))
            await RunAsync(Uv, ["venv", "--python", PythonVersion, venv], environment, log, cancellationToken);
        // Sürümler sabit ve bağımlılıklar listede tam: --no-deps ile her kurulum aynı ortamı verir.
        await RunAsync(Uv, ["pip", "install", "--python", python, "--no-deps", "--index-url", "https://download.pytorch.org/whl/cu128",
            "-r", Requirements("requirements-torch.txt")], environment, log, cancellationToken);
        // PyTorch'un içe aktarılması için gereken küçük paketler (typing_extensions, sympy...) bu listede.
        await RunAsync(Uv, ["pip", "install", "--python", python, "--no-deps", "-r", Requirements("requirements.txt")],
            environment, log, cancellationToken);
        // Ekran kartı gerçekten çalışıyor mu: 3 GB'lık model inmeden önce küçük bir float16 işlemi. is_available() yetmez;
        // desteklenmeyen kartta "no kernel image" hatası ancak işlem yapınca çıkar. Sürücü eskiyse burada anlaşılır.
        await RunAsync(python, ["-I", "-c", string.Join("\n",
                "import math, torch",
                "assert torch.cuda.is_available(), 'CUDA yok: NVIDIA sürücüsünü güncelleyin'",
                "x = torch.randn(512, 512, device='cuda', dtype=torch.float16)",
                "value = (x @ x).float().abs().mean().item()",
                "assert math.isfinite(value), 'ekran kartı hatalı sonuç verdi'",
                "print(torch.cuda.get_device_name(0), torch.cuda.get_device_capability(0))")],
            environment, log, cancellationToken, hint: "Ekran kartı bu ses motorunu çalıştıramadı; NVIDIA sürücüsünü güncelleyip yeniden deneyin.");
        // Model: sınanmış sürüm iner; sunucu çevrimdışı açılırken "main" bu sürümü göstersin.
        var download = string.Join("\n",
            "import os, sys",
            "from huggingface_hub import snapshot_download",
            $"path = snapshot_download('{ModelRepository}', revision='{ModelRevision}')",
            $"refs = os.path.join(os.environ['HF_HOME'], 'hub', 'models--{ModelRepository.Replace("/", "--")}', 'refs')",
            "os.makedirs(refs, exist_ok=True)",
            $"open(os.path.join(refs, 'main'), 'w').write('{ModelRevision}')",
            "print(path)");
        await RunAsync(python, ["-I", "-c", download], environment, log, cancellationToken);
        // Ana model diskte yarım hassasiyette saklanır (~1,2 GB az): sunucu onu zaten float16 yükler, ses bit bit aynı kalır.
        // Geliştiricinin verdiği ortak önbelleğe (VICEDUB_HF_HOME) dokunulmaz.
        if (Environment.GetEnvironmentVariable("VICEDUB_HF_HOME") is null)
        {
            var snapshot = Path.Combine(hfHome, "hub", $"models--{ModelRepository.Replace("/", "--")}", "snapshots", ModelRevision);
            await RunAsync(python, ["-I", Path.Combine(AppContext.BaseDirectory, "omnivoice", "half_model.py"), snapshot],
                environment, log, cancellationToken);
        }
        // Paketler eksiksiz mi: ses motoru içe aktarılabiliyor.
        await RunAsync(python, ["-I", "-c", "import omnivoice, torch; print('omnivoice hazır', torch.__version__)"],
            environment, log, cancellationToken);
        if (sharedCache is null) TryDelete(cache);

        var json = JsonSerializer.Serialize(new { python, hfHome }, new JsonSerializerOptions { WriteIndented = true });
        Directory.CreateDirectory(Path.GetDirectoryName(configFile)!);
        await File.WriteAllTextAsync(configFile, json, cancellationToken);
        VoiceInstallStatus.Current = new VoiceInstallStatus(1, 0, TimeSpan.Zero);
        progress.Report(1);
        SubtitleLog.Write($"Ses motoru kuruldu: {started.Elapsed.TotalMinutes:F1} dk");
    }

    /// <summary>Klasörün olduğu diskte boş bayt; ölçülemeyince null (denetim atlanır).</summary>
    private static long? FreeBytes(string folder)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(folder));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Ağ koptuğunda aynı adım en çok bu kadar kez denenir (ilki dahil).</summary>
    private const int NetworkAttempts = 3;

    /// <param name="hint">Adım başarısız olursa hatanın başına konan, kullanıcıya ne yapacağını söyleyen cümle.</param>
    private static async Task RunAsync(string file, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment,
                                       string log, CancellationToken cancellationToken, string? hint = null)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await RunOnceAsync(file, arguments, environment, log, cancellationToken, hint);
                return;
            }
            catch (IOException error) when (hint is null && attempt < NetworkAttempts && VoiceInstallStatus.IsTransientNetwork(error.Message))
            {
                SubtitleLog.Write($"İndirme ağı koptu ({attempt}/{NetworkAttempts}), yeniden deneniyor.");
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), cancellationToken);
            }
            catch (IOException error) when (hint is null)
            {
                throw new IOException(VoiceInstallStatus.FriendlyFailure(error.Message, log));
            }
        }
    }

    /// <param name="hint">Adım başarısız olursa hatanın başına konan, kullanıcıya ne yapacağını söyleyen cümle.</param>
    private static async Task RunOnceAsync(string file, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment,
                                       string log, CancellationToken cancellationToken, string? hint = null)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        foreach (var (key, value) in environment) start.Environment[key] = value;
        var tail = new Queue<string>();
        void Line(string? line)
        {
            if (line is null) return;
            lock (tail)
            {
                File.AppendAllText(log, line + Environment.NewLine);
                tail.Enqueue(line);
                if (tail.Count > 8) tail.Dequeue();
            }
        }
        lock (tail) File.AppendAllText(log, $"> {Path.GetFileName(file)} {string.Join(' ', arguments)}{Environment.NewLine}");
        Process process;
        try
        {
            process = Process.Start(start) ?? throw new IOException($"{Path.GetFileName(file)} açılamadı.");
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new IOException($"{Path.GetFileName(file)} açılamadı: {error.Message}");
        }
        using (process)
        {
            process.OutputDataReceived += (_, e) => Line(e.Data);
            process.ErrorDataReceived += (_, e) => Line(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                throw;
            }
            if (process.ExitCode != 0)
            {
                string last;
                lock (tail) last = string.Join(" ", tail.Where(l => l.Trim().Length > 0).TakeLast(2));
                SubtitleLog.Write($"Ses motoru kurulamadı ({Path.GetFileName(file)}, çıkış {process.ExitCode}): {last}");
                // Ham çıktı burada kalır; RunAsync son denemede Türkçe cümleye çevirir. hint varsa o cümle yeter.
                throw new IOException(hint is null ? last : $"{hint} ({last}; ayrıntı: {log})");
            }
        }
    }

    /// <summary>Kaldırırken: ViceDub'ın kurduğu ses motoru klasörünü ve ayarını siler (başka bir Python ortamına dokunmaz).</summary>
    public static void RemoveQuietly()
    {
        var root = Root;
        if (!Directory.Exists(root)) return;
        // Binlerce dosya: kaldırma kancası beklemesin, silme ayrı süreçte sürsün.
        try
        {
            Process.Start(new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", "rd", "/s", "/q", root }, UseShellExecute = false, CreateNoWindow = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            TryDelete(root);
        }
        try
        {
            if (File.Exists(LocalDubbingModel.ConfigFile) && File.ReadAllText(LocalDubbingModel.ConfigFile).Contains(root.Replace(@"\", @"\\"), StringComparison.OrdinalIgnoreCase))
                File.Delete(LocalDubbingModel.ConfigFile);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static long FolderBytes(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return 0;
            long total = 0;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
                total += file.Length;
            return total;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    private static void TryDelete(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}
