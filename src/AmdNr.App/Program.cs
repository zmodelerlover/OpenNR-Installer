using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Avalonia;
using AmdNr.Core;

namespace AmdNr.App;

internal static class Program
{
    /// <summary>What an update, or a moved data folder, starts the new executable with: it waits for the
    /// old one to let go, where a second start by hand gives up at once and brings the first one forward.</summary>
    public const string AfterUpdate = "--after-update";

    [STAThread]
    public static void Main(string[] args)
    {
        if (OperatingSystem.IsLinux()) LinuxIcu.RestartWithoutItIfMissing(args);
        if (OperatingSystem.IsLinux() && args is not ["--version" or "--help", ..] && LinuxOpenSsl.IsMissing())
        {
            LinuxOpenSsl.Say();
            Environment.ExitCode = 1;
            // Opened by a double click nobody reads that, so a window says it too, when there is a screen.
            if (SelfTestRun.Handles(args)) return;
            try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
            catch (Exception e) { Console.Error.WriteLine($"(No window: {e.Message})"); }
            return;
        }
        // Linux, from a terminal: the version an update is tried with, and the self-test.
        if (!OperatingSystem.IsWindows() && SelfTestRun.Handles(args))
        {
            Environment.ExitCode = SelfTestRun.Run(args);
            return;
        }
        // One copy per data folder. Two write the same games.json -- the last to save wins, and the
        // other's games are gone -- and the same cache and game folders, each with its own idea of
        // what is busy. Double-clicking twice is all it takes; the second one brings the first to
        // the front instead. Keyed on Home, which names the data folder: a copy started while the
        // data moves would otherwise be one with the old folder and one with the new.
        var name = @"Local\AmdNrInstaller-"
                   + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(AppPaths.Home.ToUpperInvariant())))[..16];
        using var single = new Mutex(false, name);
        bool mine;
        try { mine = single.WaitOne(args.Contains(AfterUpdate) ? TimeSpan.FromSeconds(20) : TimeSpan.Zero); }
        catch (AbandonedMutexException) { mine = true; } // the other one ended without letting go
        if (!mine)
        {
            ShowRunning();
            return;
        }
        try { BuildAvaloniaApp().StartWithClassicDesktopLifetime(args); }
        catch (DllNotFoundException e) when (OperatingSystem.IsLinux())
        {
            // A system with no desktop libraries: say which one instead of a stack trace.
            Console.Error.WriteLine($"OpenNR Installer needs a desktop library this system does not have: {e.Message.Split(". ")[0]}.");
            Console.Error.WriteLine("Install libX11, libICE, libSM and fontconfig with your package manager and start it again.");
            Environment.ExitCode = 1;
        }
        finally { single.ReleaseMutex(); }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
        return OperatingSystem.IsWindows() ? builder : LinuxFrameRate.Configure(builder);
    }

    /// <summary>The copy already running, to the front, and out of the taskbar if it was minimised.
    /// Found by process name, so one renamed "(1).exe" is not found, and this just exits.</summary>
    private static void ShowRunning()
    {
        using var me = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(me.ProcessName))
        {
            using (other)
            {
                if (other.Id == me.Id || !OperatingSystem.IsWindows() || other.MainWindowHandle == IntPtr.Zero) continue;
                if (IsIconic(other.MainWindowHandle)) ShowWindow(other.MainWindowHandle, 9); // SW_RESTORE
                SetForegroundWindow(other.MainWindowHandle);
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
