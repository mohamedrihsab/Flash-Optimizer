using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using FluidOpt.Core;

namespace FluidOpt.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        // Cap WPF animation framerate to 24 fps to eliminate GPU/battery drain on high-refresh laptops
        Timeline.DesiredFrameRateProperty.OverrideMetadata(
            typeof(Timeline),
            new FrameworkPropertyMetadata { DefaultValue = 24 });

        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash("DispatcherUnhandledException", args.Exception);
            GlassDialog.Show($"Unexpected UI error:\n\n{args.Exception.Message}", "Flash Optimizer", MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                LogCrash("AppDomainUnhandledException", ex);
        };

        SplashWindow? splash = null;
        try
        {
            splash = new SplashWindow();
            splash.Show();

            await Task.Delay(260);
            splash.SetStatus("Enabling Win32 & TrustedInstaller core...");
            await Task.Run(() =>
            {
                try { _ = NativeCore.GetCoreVersion(); } catch { }
                try { _ = NativeCore.EnablePrivilegesRaw(); } catch { }
            });

            await Task.Delay(280);
            splash.SetStatus("Loading hardware guardrails...");
            await Task.Run(() =>
            {
                try { _ = NativeCore.GetHardwareProfile(); } catch { }
            });

            await Task.Delay(320);
            splash.SetStatus("Opening Flash Optimizer...");

            var main = new MainWindow();
            MainWindow = main;
            main.Show();
            ShutdownMode = ShutdownMode.OnMainWindowClose;

            await splash.FadeOutAndCloseAsync();
            main.Activate();
        }
        catch (Exception ex)
        {
            LogCrash("OnStartup", ex);
            try { splash?.Close(); } catch { }
            try { GlassDialog.Show($"Flash Optimizer failed to start:\n\n{ex}", "Flash Optimizer Startup Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            catch { MessageBox.Show($"Flash Optimizer failed to start:\n\n{ex}", "Flash Optimizer Startup Error", MessageBoxButton.OK, MessageBoxImage.Error); }
            Shutdown(1);
        }
    }

    private static void LogCrash(string source, Exception ex)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "FlashOptimizer",
                "logs");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"[{DateTime.UtcNow:O}] [{source}] {ex}{Environment.NewLine}{Environment.NewLine}");
        }
        catch
        {
        }
    }
}
