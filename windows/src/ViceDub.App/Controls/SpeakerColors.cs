// SPDX-License-Identifier: AGPL-3.0-only

using System.Windows.Media;

namespace ViceDub.App.Controls;

/// <summary>
/// Konuşanların renkleri: ana karakterler sabit (Jason mavi, Lucia pembe, Cal turuncu), ötekiler adlarından türeyen
/// sabit bir renk. Canlı sayfasında ve oyun üstü altyazıda aynıdır.
/// </summary>
public static class SpeakerColors
{
    public static readonly Color Jason = Color.FromRgb(0x6F, 0xD8, 0xFF);
    public static readonly Color Lucia = Color.FromRgb(0xFF, 0x7F, 0xB3);
    public static readonly Color Cal = Color.FromRgb(0xFF, 0xC5, 0x6B);
    public static readonly Color Unknown = Color.FromRgb(0xB9, 0xA9, 0xD6);

    private static readonly Color[] Palette =
    [
        Color.FromRgb(0x9A, 0xA7, 0xFF), Color.FromRgb(0x8F, 0xE0, 0xB0), Color.FromRgb(0xFF, 0xA3, 0x8A),
        Color.FromRgb(0xE6, 0xA8, 0xFF), Color.FromRgb(0xFF, 0xD2, 0x7A), Color.FromRgb(0xC9, 0xB3, 0x8F),
    ];

    public static Color For(string? speaker)
    {
        if (string.IsNullOrWhiteSpace(speaker)) return Unknown;
        var key = speaker.Trim().ToUpperInvariant();
        switch (key)
        {
            case "JASON": return Jason;
            case "LUCIA": return Lucia;
            case "CAL": return Cal;
        }
        var hash = key.Aggregate(17, (sum, c) => unchecked(sum * 31 + c));
        return Palette[(int)((uint)hash % Palette.Length)];
    }

    public static SolidColorBrush Brush(string? speaker)
    {
        var brush = new SolidColorBrush(For(speaker));
        brush.Freeze();
        return brush;
    }
}
