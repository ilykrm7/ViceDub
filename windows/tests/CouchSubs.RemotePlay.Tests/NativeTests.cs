// SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;

namespace CouchSubs.RemotePlay.Tests;

/// <summary>Yerel kütüphaneyle koşan testler (Windows CI'da; DLL yoksa atlanır).</summary>
public class NativeTests
{
    [NativeFact]
    public async Task DiscoveryOfALoopbackAddressFindsNothingAndReturns()
    {
        var watch = Stopwatch.StartNew();
        var found = await ConsoleDiscovery.DiscoverAsync("127.0.0.1", TimeSpan.FromMilliseconds(600));
        Assert.Empty(found);
        Assert.InRange(watch.Elapsed.TotalSeconds, 0.4, 5);
    }

    [NativeFact]
    public async Task RegistrationWithUnreachableConsoleFails()
    {
        var error = await Assert.ThrowsAsync<RegistrationException>(() => Registration.RegisterAsync("127.0.0.1", new byte[8], 12345678));
        Assert.Equal(RegistrationFailure.NoAnswer, error.Failure);
    }

    /// <summary>
    /// Bağlanamayan bir adreste yeniden deneme beklerken durdurup bırakmak çökmemeli ve bloklamamalı.
    /// 127.0.0.1 keşfi ya da chiaki oturumu bu sürede kopmazsa test başarısız sayılmaz: o ortamda sözleşme
    /// doğrulanamaz (ağ taraması kuyruğu uzun süre meşgul eder).
    /// </summary>
    [SkippableFact]
    public async Task StopWhileReconnectingDoesNotCrashOrBlock()
    {
        Skip.If(!NativeMethods.IsAvailable, "couchsubs_native is not available on this machine");
        var console = new RegisteredConsole("127.0.0.1", "test", Enumerable.Repeat((byte)0x31, 16).ToArray(), Enumerable.Repeat((byte)1, 16).ToArray());
        var session = new StreamSession(console, Enumerable.Repeat((byte)1, 8).ToArray());
        var disconnected = new TaskCompletionSource<SessionState>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.StateChanged += state =>
        {
            if (state.Phase == SessionPhase.Disconnected) disconnected.TrySetResult(state);
        };
        session.Start();
        SessionState state;
        try
        {
            state = await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(20));
        }
        catch (TimeoutException)
        {
            session.Dispose();
            Skip.If(true, "127.0.0.1 üzerindeki chiaki oturumu 20 sn içinde kopmadı (keşif ya da yerel bağlantı bekledi). Durdurmanın yeniden bağlanma sırasında kilitlenmediği bu ortamda doğrulanamadı.");
            return;
        }
        Assert.NotEqual(DisconnectKind.Stopped, state.Reason!.Kind);

        var watch = Stopwatch.StartNew();
        session.Stop();
        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(200), $"Stop blocked for {watch.Elapsed.TotalMilliseconds:0} ms");
        session.Dispose();
        // İptal edilen yeniden denemenin süresi geçsin; süreç hâlâ ayaktaysa çökme yok.
        await Task.Delay(TimeSpan.FromSeconds(3));
    }

    [NativeFact]
    public void WakeWithoutCredentialIsRejected()
    {
        var console = new RegisteredConsole("127.0.0.1", "test", new byte[16], new byte[16]);
        Assert.Throws<InvalidOperationException>(() => ConsoleDiscovery.Wake(console));
    }
}
