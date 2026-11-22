// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Net.Http;
using CouchSubs.Core.Dubbing;
using CouchSubs.Shell;

namespace ViceDub.App.Services;

/// <summary>
/// Google Cloud Text-to-Speech, Chirp 3 HD sesleri. İndirme yok; kullanıcının API anahtarı şifreli depoda (secure.dat,
/// DPAPI) durur. Seslendirilen satırlar %LOCALAPPDATA%\CouchSubs-Dublaj\tts-cache\google altında saklanır. Pocket TTS
/// kuruluysa Google'ın yanıt vermediği satırlar onunla okunur.
/// </summary>
internal sealed class GoogleDubbingModel(PocketDubbingModel? pocket) : IDubbingModel
{
    internal static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static string CacheDirectory => Path.Combine(AppPaths.Data, "tts-cache", "google");

    /// <summary>"Kurulu" demek anahtar girilmiş demek.</summary>
    public bool IsInstalled => Key() is { Length: > 0 };
    public long DownloadBytes => 0;
    public Task DownloadAsync(IProgress<double> progress, CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Yedek Pocket TTS'in örnek sesleri (altyazı sunucusundan ona verilir); Pocket yoksa boş.</summary>
    public byte[] VoiceFile(DubbingVoice voice) => pocket is { IsInstalled: true } local ? local.VoiceFile(voice) : [];

    public ISpeechSynthesizer CreateSynthesizer() =>
        new CachedSpeechSynthesizer(new GoogleTtsClient(Http, Key), CacheDirectory,
            () => pocket is { IsInstalled: true } local ? local.CreateSynthesizer() : null);

    private static string? Key() => SecureStore.Default.Load<string>(StoreKeys.GoogleTtsKey);
}
