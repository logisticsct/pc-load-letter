using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace PCLoadMonitor;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--sensors", .. var skip]) { SensorReader.Run(skip.FirstOrDefault() ?? "", skip.ElementAtOrDefault(1) ?? ""); return 0; }
        if (args is ["--vram"]) { VramWorkerGpu.Start(); return 0; }
#if LINUX
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create); // a new account may not have it yet, and everything is saved there
#endif
#if DEMO
        if (args is ["--check", .. var rest]) return Checks.Run(rest);
#endif
        Theme.Load();
        Lang.Load();
        if (args is ["--printer", var level, var file]) { Printer3D.Run(level, file); return 0; }
        DriveTest.CleanUp();
        AppBuilder.Configure<App>().UsePlatformDetect().With(new MacOSPlatformOptions { ShowInDock = true }).StartWithClassicDesktopLifetime([]);
        return 0;
    }
}

sealed class App : Avalonia.Application
{
    public override void Initialize() => Name = "PC Load Letter";

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = new MainForm();
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnMainWindowClose;
            desktop.MainWindow = main.Window;
            // Anything unexpected goes into the log with enough detail to fix it, instead of closing the app in the middle of a test
            Dispatcher.UIThread.UnhandledException += (_, e) => { main.Crashed(e.Exception); e.Handled = true; };
            var menu = new Avalonia.Controls.NativeMenu();
            var about = new Avalonia.Controls.NativeMenuItem("About PC Load Letter");
            about.Click += (_, _) => main.ShowCredits();
            menu.Add(about);
            Avalonia.Controls.NativeMenu.SetMenu(this, menu);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
