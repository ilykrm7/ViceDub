// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text.Json;
using System.Windows;

namespace ViceDub.App.Services;

/// <summary>
/// Ana pencerenin son yeri ve boyutu (veri klasöründe vicedub-pencere.json). Kayıtlı yer artık hiçbir ekrana düşmüyorsa
/// (ekran çıkarıldı, çözünürlük değişti) kullanılmaz; pencere yeniden ekrana göre açılır.
/// </summary>
public static class WindowPlacement
{
    public sealed record Bounds(double Left, double Top, double Width, double Height, bool Maximized);

    private static string File => Path.Combine(global::CouchSubs.Core.DataFolder.Root, "vicedub-pencere.json");

    public static void Save(Window window)
    {
        try
        {
            var normal = window.WindowState == WindowState.Normal
                ? new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight)
                : window.RestoreBounds;
            if (normal.IsEmpty || normal.Width < 100) return;
            var bounds = new Bounds(normal.Left, normal.Top, normal.Width, normal.Height, window.WindowState == WindowState.Maximized);
            System.IO.File.WriteAllText(File, JsonSerializer.Serialize(bounds));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Yer kaydedilemedi: bir sonraki açılış ekrana göre olur.
        }
    }

    public static Bounds? Load()
    {
        try
        {
            if (!System.IO.File.Exists(File)) return null;
            var saved = JsonSerializer.Deserialize<Bounds>(System.IO.File.ReadAllText(File));
            return saved is not null && Fits(saved, new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)) ? saved : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Kayıtlı pencere ekranlara sığıyor ve başlık çubuğu görünür kalıyor mu.</summary>
    internal static bool Fits(Bounds saved, Rect screens)
    {
        if (saved.Width < 600 || saved.Height < 400 || saved.Width > screens.Width || saved.Height > screens.Height) return false;
        var titleBar = new Rect(saved.Left + 40, saved.Top, Math.Max(1, saved.Width - 80), 30);
        titleBar.Intersect(screens);
        return !titleBar.IsEmpty && titleBar.Width >= 200;
    }
}
