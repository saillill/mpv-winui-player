using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Settings;
using Microsoft.Windows.AppLifecycle;
using mpv_winui.Domains.Interpolation;
using mpv_winui.Infrastructure.Common;
using System;
using System.Threading;
using WinRT;

namespace mpv_winui
{
    public class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // VapourSynth's Python lookup reads the environment block the
            // process was created with. When interpolation is on, relaunch once
            // with the imported runtime's environment before any window exists.
            if (InterpolationRuntime.TryRelaunchForEnvironment(args))
            {
                return;
            }

            // Before anything can activate mpv_winrt.dll: its import of
            // mpv-2.dll binds to the module already loaded under that name, so
            // the optional core has to be in memory first. With no alternate
            // selected this is a settings read and nothing else.
            CoreBootstrap.Apply();

            InterpolationRuntime.ConfigureAtStartup();

            ComWrappersSupport.InitializeComWrappers();

            var activatedArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
            var instance = AppInstance.FindOrRegisterForKey("main");
            if (!instance.IsCurrent)
            {
                instance.RedirectActivationToAsync(activatedArgs).GetAwaiter().GetResult();
                return;
            }
            instance.Activated += OnActivated;

            XamlOptionalChanges.EnableChange(XamlChangeId.DefaultStyleOptimizations);
            XamlOptionalChanges.EnableChange(XamlChangeId.OptimizeApplyStyles);
            XamlOptionalChanges.EnableChange(XamlChangeId.IconNoGridOptimization);
            XamlOptionalChanges.EnableChange(XamlChangeId.DeferContextFlyoutInit);
            Application.Start((p) =>
            {
                var context = new DefaultSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(context);
                _ = new App();
            });
        }

        private static void OnActivated(object? _, AppActivationArguments args)
        {
            if (Application.Current is App app)
            {
                app.OnActivated(args);
            }
        }
    }
}
