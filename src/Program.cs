namespace PCLoadMonitor;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--sensors", var pipe, ..])
        {
            try { SensorClient.RunHelper(pipe, args.Length > 2 && int.TryParse(args[2], out int n) ? n : 0, args.Length > 3 ? args[3] : ""); } catch { /* main window shows that no data arrived */ }
            return;
        }
        if (args is ["--vram"]) { VramWorkerD3D.Start(); return; }
        if (args is ["--remove-driver", var reader, .. var rest])
        {
            // rest: "force", then the pipe and keep-file of a sensor reader to start again afterwards
            try { CpuDriver.Remove(int.Parse(reader), rest.Length > 0); } catch { /* tried again the next time the app closes */ }
            if (rest.Length == 3) SensorClient.StartHelper(rest[1], SensorClient.AfterRemoval, rest[2]);
            return;
        }
        ApplicationConfiguration.Initialize();
        Theme.Load();
        Lang.Load();
        if (args is ["--printer", var level]) { PrinterWindow.Run(level); return; }
        DriveTest.CleanUp();
        // Anything unexpected goes into the log with enough detail to fix it, instead of a box in the middle of a test
        var main = new MainForm();
        Application.ThreadException += (_, e) => main.Crashed(e.Exception);
        Application.Run(main.Dash); // the dashboard is the app; graphs open on request
    }
}
