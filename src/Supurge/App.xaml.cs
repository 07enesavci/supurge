using System;
using System.Windows;
using Common;
using Supurge.Core;

namespace Supurge
{
    public partial class App : Application
    {
        private AppHost? _host;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            _host = new AppHost("Supurge", e.Args);
            if (!_host.IsFirst) { _host.SignalFirst(); Shutdown(); return; }
            _host.CatchCrashes(this);
            var store = new SettingsStore<SweepSettings>(_host.DataFolder, "ayarlar.json");
            var settings = store.Load();
            settings.Root ??= "";
            Theme.Start("#FFB454", "#9A5200", "#2A1800", "#FFFFFF", _host.ForceDark);
            var window = new MainWindow(settings, () => store.Save(settings));
            MainWindow = window;
            _host.OnShowRequested(() =>
            {
                if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
                window.Activate();
            });
            window.Show();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Theme.Stop();
            _host?.Dispose();
            base.OnExit(e);
        }
    }
}
