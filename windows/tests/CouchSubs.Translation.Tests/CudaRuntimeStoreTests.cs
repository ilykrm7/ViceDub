// SPDX-License-Identifier: AGPL-3.0-only

namespace CouchSubs.Translation.Tests;

public sealed class CudaRuntimeStoreTests
{
    [CudaGpuFact]
    public void RunningCpuWorkerSwitchesToGpuAfterBackgroundDownload()
    {
        var cudaDirectory = Environment.GetEnvironmentVariable("COUCHSUBS_TEST_CUDA_DIR")!;
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var engine = new Ct2MarianEngine(TestModels.Directory, 128, 4, true, null,
            ready.Task, cudaDirectory);
        Assert.False(engine.GpuActive);
        Assert.NotEmpty(engine.Translate("Hello.", CancellationToken.None));
        ready.SetResult();
        Assert.NotEmpty(engine.Translate("How are you?", CancellationToken.None));
        Assert.True(engine.GpuActive);
    }

    [CudaArchiveFact]
    public async Task OfficialArchivesInstallOnlyVerifiedRuntimeFiles()
    {
        var source = Environment.GetEnvironmentVariable("COUCHSUBS_TEST_CUDA_ARCHIVES")!;
        var directory = Path.Combine(Path.GetTempPath(), "couchsubs-cuda-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var name in new[]
            {
                "libcublas-windows-x86_64-12.8.4.1-archive.zip",
                "cuda_cudart-windows-x86_64-12.8.90-archive.zip",
            })
                File.Copy(Path.Combine(source, name), Path.Combine(directory, name));
            var store = new CudaRuntimeStore(directory);
            Assert.False(store.IsInstalled);
            await store.DownloadAsync(CancellationToken.None);
            Assert.True(store.IsInstalled);
            Assert.True(File.Exists(Path.Combine(directory, "CUDA-LICENSE.txt")));
            Assert.Empty(Directory.GetFiles(directory, "*.zip"));
            Assert.True(store.StartDownload().IsCompletedSuccessfully);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void SameLibrariesElsewhereAreLinkedInsteadOfDownloaded()
    {
        var root = Path.Combine(Path.GetTempPath(), "vicedub-cuda-link-" + Guid.NewGuid().ToString("N"));
        var donor = Path.Combine(root, "torch-lib");
        var install = Path.Combine(root, "cuda-12.8");
        Directory.CreateDirectory(donor);
        Directory.CreateDirectory(install);
        try
        {
            // Aynı adlı ve boyutlu kitaplıklar (içerik önemsiz; SetLength diske yazmadan büyütür).
            foreach (var (name, size) in new[] { ("cublas64_12.dll", 113_716_224L), ("cublasLt64_12.dll", 674_667_520L), ("cudart64_12.dll", 573_952L) })
            {
                using var file = File.Create(Path.Combine(donor, name));
                file.SetLength(size);
            }
            // Önceden indirilmiş bir kopya da bağlantıyla değiştirilir.
            File.Copy(Path.Combine(donor, "cudart64_12.dll"), Path.Combine(install, "cudart64_12.dll"));

            var store = new CudaRuntimeStore(install) { Donor = () => donor };
            Assert.True(store.TryLinkFromDonor());
            Assert.True(store.IsInstalled);
            Assert.True(store.StartDownload().IsCompletedSuccessfully);
            foreach (var name in new[] { "cublas64_12.dll", "cublasLt64_12.dll", "cudart64_12.dll" })
                Assert.True(HardLinks.SameFile(Path.Combine(donor, name), Path.Combine(install, name)), name);
            Assert.True(store.TryLinkFromDonor());

            // Kitaplıkları eksik ya da farklı sürüm bir kaynak kullanılmaz.
            var other = new CudaRuntimeStore(Path.Combine(root, "other")) { Donor = () => Path.Combine(root, "missing") };
            Assert.False(other.TryLinkFromDonor());
            Assert.False(other.IsInstalled);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}

public sealed class CudaArchiveFactAttribute : FactAttribute
{
    public CudaArchiveFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COUCHSUBS_TEST_CUDA_ARCHIVES")))
            Skip = "Official CUDA archives are not available";
    }
}

public sealed class CudaGpuFactAttribute : FactAttribute
{
    public CudaGpuFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COUCHSUBS_TEST_CUDA_DIR")) || !TestModels.ModelAvailable)
            Skip = "NVIDIA GPU, CUDA libraries, and translation model are required";
    }
}
