// SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using CouchSubs.Core;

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
    /// <summary>OmniVoice ölçümde en çok 2 GB görüntü belleği kullandı; Remote Play ve yazı tanıma da pay ister.</summary>
    public const int MinimumGpuMemoryMb = 3500;

    /// <summary>İndirilecek toplam (PyTorch ve paketler ~3,3 GB sıkıştırılmış, model 3,27 GB): kullanıcıya gösterilen sayı.</summary>
    public const long DownloadBytes = 6_500_000_000;
    // İlerleme için klasörlerin kurulum sonundaki boyutu: açılmış paketler (uv önbelleği) ve model.
    private const long PackagesBytes = 5_070_000_000;
    private const long ModelBytes = 3_270_000_000;

    public static string Uv => Path.Combine(AppContext.BaseDirectory, "uv", "uv.exe");
    private static string Requirements(string name) => Path.Combine(AppContext.BaseDirectory, "omnivoice", name);

    private static readonly Lazy<GpuInfo?> gpu = new(FindNvidiaGpu);
    public static GpuInfo? Gpu => gpu.Value;

    /// <summary>Kurulum bu bilgisayarda sunulabilir mi: kurulum araçları uygulamayla gelmiş ve ekran kartı uygun.</summary>
    public static bool CanInstall => File.Exists(Uv) && File.Exists(Requirements("requirements.txt"))
                                     && Gpu is { MemoryMb: >= MinimumGpuMemoryMb };

    /// <summary>
    /// Ses motorunun klasörü. Python araçları (uv, torch, CTranslate2) Türkçe karakterli yolları açamıyor; kullanıcı adı
    /// "İlyas" gibiyse veri klasörü de öyledir, o zaman herkesin yazabildiği C:\ProgramData altı kullanılır.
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

    public sealed record GpuInfo(string Name, int MemoryMb);

    /// <summary>NVIDIA sürücüsüyle gelen nvidia-smi'den ekran kartının adı ve belleği; NVIDIA yoksa null.</summary>
    private static GpuInfo? FindNvidiaGpu()
    {
        var smi = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (!File.Exists(smi)) return null;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(smi, "--query-gpu=name,memory.total --format=csv,noheader,nounits")
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
            });
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(5000)) { process.Kill(); return null; }
            GpuInfo? best = null;
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var comma = line.LastIndexOf(',');
                if (comma <= 0 || !int.TryParse(line[(comma + 1)..].Trim(), out var memory)) continue;
                if (best is null || memory > best.MemoryMb) best = new GpuInfo(line[..comma].Trim(), memory);
            }
            return best;
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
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
        SubtitleLog.Write($"Ses motoru kuruluyor: {root} ({Gpu?.Name}, {Gpu?.MemoryMb} MB)");
        var started = Stopwatch.StartNew();

        // İlerleme: indirilen paketler (uv önbelleği) ve model (hf) klasörlerinin büyümesi.
        long before = sharedCache is null ? 0 : FolderBytes(cache), modelBefore = FolderBytes(hfHome);
        using var timer = new Timer(_ =>
        {
            var done = Math.Max(0, FolderBytes(cache) - before) + Math.Max(0, FolderBytes(hfHome) - modelBefore);
            progress.Report(Math.Min(0.99, (double)done / (PackagesBytes + ModelBytes)));
        }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

        if (!File.Exists(python))
            await RunAsync(Uv, ["venv", "--python", PythonVersion, venv], environment, log, cancellationToken);
        // Sürümler sabit ve bağımlılıklar listede tam: --no-deps ile her kurulum aynı ortamı verir.
        await RunAsync(Uv, ["pip", "install", "--python", python, "--no-deps", "--index-url", "https://download.pytorch.org/whl/cu128",
            "-r", Requirements("requirements-torch.txt")], environment, log, cancellationToken);
        await RunAsync(Uv, ["pip", "install", "--python", python, "--no-deps", "-r", Requirements("requirements.txt")],
            environment, log, cancellationToken);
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
        // Ekran kartı gerçekten görülüyor mu (sürücü çok eskiyse CUDA açılmaz).
        await RunAsync(python, ["-I", "-c", "import torch, omnivoice; assert torch.cuda.is_available(), 'CUDA yok'; print(torch.cuda.get_device_name(0))"],
            environment, log, cancellationToken);
        if (sharedCache is null) TryDelete(cache);

        var json = JsonSerializer.Serialize(new { python, hfHome }, new JsonSerializerOptions { WriteIndented = true });
        Directory.CreateDirectory(Path.GetDirectoryName(configFile)!);
        await File.WriteAllTextAsync(configFile, json, cancellationToken);
        progress.Report(1);
        SubtitleLog.Write($"Ses motoru kuruldu: {started.Elapsed.TotalMinutes:F1} dk");
    }

    private static async Task RunAsync(string file, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment,
                                       string log, CancellationToken cancellationToken)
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
                throw new IOException($"Ses motoru kurulamadı: {last} (ayrıntı: {log})");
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
