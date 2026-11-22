// SPDX-License-Identifier: AGPL-3.0-only

using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Translation;

/// <summary>
/// ViceDub: konuşan karakterin cinsiyetini Gemini'ye sorar (dublajda doğru ses için). Addan tahmin yanılıyordu ("Andy"
/// kadın, "Méndez" erkek polis). Model oyunu ve satırlardaki ipuçlarını ("she", "ma'am", "bro") kullanır. Her karakter
/// için bir kez, arka planda sorulur; cümleler beklemez. Çeviri kotasını yemesin diye çeviriden farklı model kullanılır
/// (Gemini'nin ücretsiz sınırı model başınadır).
/// </summary>
public sealed class SpeakerGenderOracle(string key, string model = SpeakerGenderOracle.DefaultModel, HttpClient? http = null)
{
    public const string DefaultModel = "gemini-3.6-flash";
    private static readonly Lazy<HttpClient> Shared = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(15) });
    private readonly HttpClient client = http ?? Shared.Value;

    internal const string SystemPrompt =
        "You decide whether a video game character is male or female so that the Turkish dub uses a matching voice. " +
        "Use what you know about the game and its cast, and clues in the lines (pronouns such as she/he, words like ma'am, " +
        "sir, bro, girl, dude, who they talk to). Reply with exactly one word: male, female or unknown.";

    /// <summary>
    /// Karakterin cinsiyeti; model bilemezse, yanıt vermezse ya da bağlantı koparsa null. Hizmet hata kodu dönerse (429:
    /// ücretsiz hak doldu, 403: anahtar) <see cref="InvalidOperationException"/>: günlüğe "bilinmiyor" değil sebebi yazılsın.
    /// </summary>
    public async Task<VoiceGender?> AskAsync(string name, string? game, IReadOnlyList<string> lines, CancellationToken cancellationToken = default)
    {
        using var request = Build(name, game, lines);
        try
        {
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException((int)response.StatusCode == 429
                    ? $"Gemini ({model}) hakkı doldu (429)"
                    : $"Gemini ({model}) hata verdi ({(int)response.StatusCode})");
            return Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }

    internal HttpRequestMessage Build(string name, string? game, IReadOnlyList<string> lines)
    {
        var user = new StringBuilder();
        user.Append("Game: ").AppendLine(string.IsNullOrWhiteSpace(game) ? "unknown" : game);
        user.Append("Character name as shown in the subtitles: ").AppendLine(name);
        if (lines.Count > 0)
        {
            user.AppendLine("Subtitle lines (the character's own lines and lines around them):");
            foreach (var line in lines.Take(8)) user.Append("- ").AppendLine(line);
        }
        user.Append("Is this character male or female?");
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent");
        request.Headers.Add("x-goog-api-key", key.Trim());
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = SystemPrompt }) },
            ["contents"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray(new JsonObject { ["text"] = user.ToString() }),
            }),
            // Düşünen modelde düşünme de bu sınıra girer; yanıt tek sözcük.
            ["generationConfig"] = new JsonObject { ["maxOutputTokens"] = 1024, ["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = "LOW" } },
        };
        request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        return request;
    }

    /// <summary>Yanıttaki ilk metin: "female" → kadın, "male" → erkek; ikisi de değilse null.</summary>
    internal static VoiceGender? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("candidates", out var candidates) || candidates.GetArrayLength() == 0) return null;
        var text = new StringBuilder();
        if (candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts))
            foreach (var part in parts.EnumerateArray())
                if (part.TryGetProperty("text", out var piece) && !(part.TryGetProperty("thought", out var thought) && thought.ValueKind == JsonValueKind.True))
                    text.Append(piece.GetString());
        var answer = text.ToString().Trim().ToLowerInvariant();
        if (answer.Contains("female")) return VoiceGender.Female;
        if (answer.Contains("male")) return VoiceGender.Male;
        return null;
    }
}
