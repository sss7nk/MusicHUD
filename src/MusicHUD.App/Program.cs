using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;

namespace MusicHUD.App;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        var portable = args.Contains("--portable");
        var smoke = args.Contains("--smoke") && args.Length == 3 && Path.IsPathFullyQualified(args[2]);
        var profile = smoke ? Path.Combine(args[2], "Data") : portable ? Path.Combine(AppContext.BaseDirectory, "Data") : MusicHUD.Core.AppPaths.DefaultData;
        using var mutex = new Mutex(true, smoke ? @"Local\MusicHUD.Smoke" : @"Local\MusicHUD", out var first);
        if (!first)
        {
            MessageBox.Show("MusicHUD is running in the system tray.\nMusicHUD уже работает в системном трее.", "MusicHUD");
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Controller? controller = null;
        app.Startup += async (_, _) =>
        {
            try
            {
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
                    MessageBox.Show("MusicHUD could not start / Не удалось запустить MusicHUD.\n" + ex.GetType().Name, "MusicHUD");
                    app.Shutdown(1);
                }
            }
        };
        app.Exit += (_, _) => controller?.Dispose();
        app.Run();
    }
}
