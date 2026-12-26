using System.Diagnostics;
using Microsoft.Win32;

namespace PCLoadMonitor;

/// <summary>
/// Windows does not hand out CPU temperatures; LibreHardwareMonitor reads them through the signed PawnIO driver.
/// The author's own installer is carried inside this exe, unchanged. The elevated sensor reader installs it silently
/// when it is missing, and it is removed again when the app closes. A copy this app did not install is never touched.
/// </summary>
public static class CpuDriver
{
    public static bool Installed => Version != null;

    public static string? Version
    {
        get
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
                if (key != null) return key.GetValue("DisplayVersion") as string ?? "installed";
            }
            return null;
        }
    }

    /// <summary>For when no sensor reader is running to do it: asks for admin rights and removes the driver.</summary>
    public static async Task RemoveAsync()
    {
        using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--remove-driver 0 force") { UseShellExecute = true, Verb = "runas" });
        if (p != null) await p.WaitForExitAsync();
    }

    /// <summary>This app put the driver in, so it takes it out again when it closes.</summary>
    public static bool InstalledByUs => Owner == Mark.Ours;

    // Everything below runs in an elevated copy of this exe.

    const string OursKey = @"SOFTWARE\PC Load Letter", OursValue = "InstalledPawnIO";
    const string Readers = @"Global\PCLoadLetter-readers";

    /// <summary>Noted in the machine's registry, which only an administrator can write, so it survives a PC crash mid-test.</summary>
    static Mark Owner
    {
        get { using var k = Registry.LocalMachine.OpenSubKey(OursKey); return k?.GetValue(OursValue) is int v ? (Mark)v : Mark.None; }
        set
        {
            if (value != Mark.None) { using var k = Registry.LocalMachine.CreateSubKey(OursKey); k.SetValue(OursValue, (int)value); }
            else Registry.LocalMachine.DeleteSubKeyTree(OursKey, false);
        }
    }
    /// <summary>Only Ours is ever removed. Started means an install was cut short: a driver found later may be another program's.</summary>
    enum Mark { None, Ours, Started }

    /// <summary>The driver appeared while this reader was waiting for the install it had started.</summary>
    public static void Appeared() => Alone(() => { if (Installed && Owner == Mark.Started) Owner = Mark.Ours; });

    /// <summary>Installing and removing never overlap, even with the app closed and reopened quickly.</summary>
    static void Alone(Action work)
    {
        using var turn = new Mutex(false, @"Global\PCLoadLetter-driver");
        try { if (!turn.WaitOne(120000)) return; } catch (AbandonedMutexException) { /* the last holder died; it is our turn */ }
        try { work(); } finally { turn.ReleaseMutex(); }
    }

    static EventWaitHandle? _reading; // exists for as long as any sensor reader is alive

    /// <summary>Called by a sensor reader before it opens the hardware. True if the driver was installed just now.</summary>
    public static bool Prepare(bool install, Action installing)
    {
        bool fresh = false;
        Alone(() =>
        {
            _reading ??= new EventWaitHandle(false, EventResetMode.ManualReset, Readers);
            if (!Installed || Owner == Mark.Started) Owner = Mark.None; // left over from an install that never finished
            if (!install || Installed) return;
            installing();
            Setup("-install -silent");
            fresh = Installed;
        });
        return fresh;
    }

    /// <summary>The visible installer, for when the silent one did not work: it shows what is wrong.</summary>
    public static void RunInstaller() => Alone(() => { if (!Installed) Setup("-install"); });

    /// <summary>Waits for the sensor reader to be gone, then takes the driver out, if this app put it in and nothing else here uses it.</summary>
    /// <param name="force">The user asked for it: remove it whoever installed it.</param>
    public static void Remove(int reader, bool force)
    {
        if (reader != 0) try { using var p = Process.GetProcessById(reader); p.WaitForExit(30000); } catch (ArgumentException) { /* already gone */ }
        Alone(() =>
        {
            using (new EventWaitHandle(false, EventResetMode.ManualReset, Readers, out bool last)) if (!last && !force) return;
            if (Owner != Mark.Ours && !force) return;
            if (Installed) Setup("-uninstall -silent");
            if (!Installed) Owner = Mark.None;
        });
    }

    static void Setup(string arguments)
    {
        var path = Path.Combine(Path.GetTempPath(), $"PawnIO_setup_{Guid.NewGuid():N}.exe");
        try
        {
            using var inside = typeof(CpuDriver).Assembly.GetManifestResourceStream("PawnIO_setup.exe")!;
            using (var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None)) inside.CopyTo(to);
            // It is about to run as administrator, so hold it open (nothing can swap it) and make sure it is still ours.
            using var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            inside.Position = 0;
            if (!System.Security.Cryptography.SHA256.HashData(hold).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(inside))) return;
            bool install = arguments.StartsWith("-install");
            if (install) Owner = Mark.Started;
            using var p = Process.Start(new ProcessStartInfo(path, arguments) { UseShellExecute = false });
            // The other temperatures wait for this, so a stuck installer only gets so long. It may still finish later; see Appeared.
            bool done = true;
            if (arguments.EndsWith("-silent")) done = p?.WaitForExit(30000) ?? true; else p?.WaitForExit();
            if (install && Installed) Owner = Mark.Ours;
            else if (install && done) Owner = Mark.None;
        }
        finally { try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
