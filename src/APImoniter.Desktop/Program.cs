using APImoniter.Core;

namespace APImoniter.Desktop;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\APImoniter.OfflineTray.3e67c6a8", out bool firstInstance);
        if (!firstInstance)
        {
            return;
        }

        try
        {
            ApplicationConfiguration.Initialize();
            Application.SetColorMode(SystemColorMode.System);

            using Stream iconResource = typeof(Program).Assembly.GetManifestResourceStream("APImoniter.Tray.ico")
                ?? throw new InvalidOperationException("The embedded application icon is missing.");
            using var windowIcon = new Icon(iconResource, SystemInformation.IconSize);
            iconResource.Position = 0;
            using var trayIcon = new Icon(iconResource, SystemInformation.SmallIconSize);

            var clock = TimeProvider.System;
            var refresh = new RefreshController(new DemoUsageSource(clock), clock);
            using var context = new TrayApplicationContext(refresh, windowIcon, trayIcon);
            Application.Run(context);
        }
        finally
        {
            instance.ReleaseMutex();
        }
    }
}
