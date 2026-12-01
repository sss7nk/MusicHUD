using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace SenkifyMH.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var portable = args.Contains("--portable");
        var smoke = args.Contains("--smoke") && args.Length == 3 && Path.IsPathFullyQualified(args[2]);
        var profile = smoke ? Path.Combine(args[2], "Data") : portable ? Path.Combine(AppContext.BaseDirectory, "Data") : SenkifyMH.Core.AppPaths.DefaultData;
        using var mutex = new Mutex(true, smoke ? @"Local\SenkifyMH.Smoke" : @"Local\MusicHUD", out var first);
        if (!first)
        {
            MessageBox.Show("SenkifyMH is running in the system tray.\nSenkifyMH уже работает в системном трее.", "SenkifyMH");
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Controller? controller = null;
        app.Startup += async (_, _) =>
        {
            try
            {
                if (!smoke && !portable) SenkifyMH.Core.ProfileMigration.RunDefault();
                controller = new Controller(profile, portable, smoke);
                controller.Start(args.Contains("--background"));
                if (smoke) await controller.Smoke(args[2]);
            }
            catch (Exception ex)
            {
                if (smoke)
                {
                    File.WriteAllText(Path.Combine(args[2], "smoke-failure.txt"), ex.ToString());
                    app.Shutdown(1);
                }
                else
                {
                    MessageBox.Show("SenkifyMH could not start / Не удалось запустить SenkifyMH.\n" + ex.GetType().Name, "SenkifyMH");
                    app.Shutdown(1);
                }
            }
        };
        app.Exit += (_, _) => controller?.Dispose();
        app.Run();
    }
}
