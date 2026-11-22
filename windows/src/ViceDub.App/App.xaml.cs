// SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.CompilerServices;
using System.Windows;
using ViceDub.App.Services;
using ViceDub.App.Theme;
using CouchSubs.Core;
using CouchSubs.Shell;

namespace ViceDub.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var renderFolder = e.Args is ["--render-screens", var folder] ? folder : null;
        if (e.Args is ["--render-vicedub", var pagesFolder])
        {
            Services.ScreenRenderer.RunViceDub(this, pagesFolder);
            return;
        }
        // Eksik bir DLL, onu kullanan yöntem derlenirken hata verir. Bu yüzden denetim ve yakalama burada, uygulamanın
        // kendi türlerine dokunan kod ise ayrı yöntemde (Start) durur.
        var missing = StartupGuard.MissingFiles(AppContext.BaseDirectory);
        if (missing.Count > 0)
        {
            StartupGuard.Fail(this, StartupGuard.MissingMessage(missing), null, renderFolder);
            return;
        }
        if (renderFolder is null) StartupGuard.Watch(this);
        try
        {
            Start(renderFolder);
        }
        catch (Exception error)
        {
            StartupGuard.Fail(this, StartupGuard.ErrorMessage(error), error, renderFolder);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    void Start(string? renderFolder)
    {
        Controls.SmoothScroll.Register();
        if (renderFolder is not null)
        {
            ScreenRenderer.Run(this, renderFolder);
            return;
        }
        // Remote Play öndeyken Windows bu uygulamayı "arka plan" sayıp kısmasın (yazı tanıma yavaşlar).
        ProcessSpeed.DisableThrottling(System.Diagnostics.Process.GetCurrentProcess().Handle);
        RemotePlayDiagnostics.Start();
        var controller = new AppController(new LiveServices(), new DpapiAppStore(), new FileSettingsStore(), new WindowsSleepGuard(),
            Localizer.Current, action => Dispatcher.BeginInvoke(action))
        {
            // Samsung'un sertifika için giriş sayfası varsayılan tarayıcıda açılır.
            OpenInBrowser = BrowserLauncher.Open,
        };
        // Görünüm (varsayılan koyu) pencere açılmadan uygulanır; ayarlarda değişince anında yenilenir.
        ThemeManager.Use(Resources, controller.Settings.Appearance);
        ThemeManager.Follow(Resources);
        controller.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(AppController.Settings)) return;
            var appearance = controller.Settings.Appearance;
            if (Dispatcher.CheckAccess()) ThemeManager.Use(Resources, appearance);
            else Dispatcher.BeginInvoke(() => ThemeManager.Use(Resources, appearance));
        };
        var window = new Views.ViceDubWindow(controller);
        MainWindow = window;
        window.Show();
    }
}
