// SPDX-License-Identifier: AGPL-3.0-only

using Xunit;

namespace CouchSubs.Core.Tests;

public class DataFolderTests
{
    [Fact]
    public void ForkFolderIsSeparateFromTheOfficialApp()
    {
        Assert.EndsWith("CouchSubs-Dublaj", DataFolder.Root);
        Assert.NotEqual(DataFolder.Official, DataFolder.Root);
    }

    [Fact]
    public void PointerFileNextToTheAppMovesTheDataFolder()
    {
        var temp = Path.Combine(Path.GetTempPath(), "couchsubs-pointer-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(temp, "app");
        try
        {
            Directory.CreateDirectory(app);
            var local = Path.Combine(temp, "local");
            Assert.Equal(Path.Combine(local, "CouchSubs-Dublaj"), DataFolder.Resolve(app, local));

            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), "# açıklama\n..\\veri\n");
            Assert.Equal(Path.Combine(temp, "veri"), DataFolder.Resolve(app, local));

            var absolute = Path.Combine(temp, "baska");
            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), absolute);
            Assert.Equal(absolute, DataFolder.Resolve(app, local));

            // Boş dosya yok sayılır.
            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), "\n  \n");
            Assert.Equal(Path.Combine(local, "CouchSubs-Dublaj"), DataFolder.Resolve(app, local));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void SeedingCopiesSettingsButNotLogsAndRunsOnce()
    {
        var temp = Path.Combine(Path.GetTempPath(), "couchsubs-seed-" + Guid.NewGuid().ToString("N"));
        var official = Path.Combine(temp, "official");
        var fork = Path.Combine(temp, "fork");
        try
        {
            Directory.CreateDirectory(Path.Combine(official, "models", "tts-tr", "rev", "voices"));
            File.WriteAllText(Path.Combine(official, "settings.json"), "{}");
            File.WriteAllText(Path.Combine(official, "secure.dat"), "x");
            File.WriteAllText(Path.Combine(official, "altyazi.log"), "log");
            File.WriteAllText(Path.Combine(official, "models", "tts-tr", "rev", "voices", "male_1.wav"), "wav");
            Directory.CreateDirectory(Path.Combine(official, "webview"));

            DataFolder.Seed(official, fork);
            Assert.True(File.Exists(Path.Combine(fork, "settings.json")));
            Assert.True(File.Exists(Path.Combine(fork, "secure.dat")));
            Assert.True(File.Exists(Path.Combine(fork, "models", "tts-tr", "rev", "voices", "male_1.wav")));
            Assert.False(File.Exists(Path.Combine(fork, "altyazi.log")));
            Assert.False(Directory.Exists(Path.Combine(fork, "webview")));

            // Fork'un kendi ayarı sonraki açılışta ezilmez.
            File.WriteAllText(Path.Combine(fork, "settings.json"), "{\"fork\":true}");
            File.WriteAllText(Path.Combine(official, "settings.json"), "{\"official\":true}");
            DataFolder.Seed(official, fork);
            Assert.Equal("{\"fork\":true}", File.ReadAllText(Path.Combine(fork, "settings.json")));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }
}
