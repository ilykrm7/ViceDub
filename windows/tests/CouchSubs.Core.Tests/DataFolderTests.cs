// SPDX-License-Identifier: AGPL-3.0-only

using Xunit;

namespace CouchSubs.Core.Tests;

public class DataFolderTests
{
    [Fact]
    public void ViceDubHasItsOwnFolder() => Assert.EndsWith("ViceDub", DataFolder.Root);

    [Theory]
    [InlineData("CouchSubs'ı yeniden açın", "ViceDub'ı yeniden açın")]
    [InlineData("CouchSubs'ın ayarları", "ViceDub'ın ayarları")]
    [InlineData("About CouchSubs", "About ViceDub")]
    [InlineData("Jason: Hey", "Jason: Hey")]
    public void ScreenTextsSayViceDub(string text, string shown) => Assert.Equal(shown, Localizer.Brand(text));

    [Fact]
    public void PointerFileNextToTheAppMovesTheDataFolder()
    {
        var temp = Path.Combine(Path.GetTempPath(), "couchsubs-pointer-" + Guid.NewGuid().ToString("N"));
        var app = Path.Combine(temp, "app");
        try
        {
            Directory.CreateDirectory(app);
            var local = Path.Combine(temp, "local");
            Assert.Equal(Path.Combine(local, "ViceDub"), DataFolder.Resolve(app, local));

            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), "# açıklama\n..\\veri\n");
            Assert.Equal(Path.Combine(temp, "veri"), DataFolder.Resolve(app, local));

            var absolute = Path.Combine(temp, "baska");
            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), absolute);
            Assert.Equal(absolute, DataFolder.Resolve(app, local));

            // Boş dosya yok sayılır.
            File.WriteAllText(Path.Combine(app, DataFolder.PointerFile), "\n  \n");
            Assert.Equal(Path.Combine(local, "ViceDub"), DataFolder.Resolve(app, local));
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch (IOException) { }
        }
    }
}
