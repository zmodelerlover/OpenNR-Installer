// The window's frame rate outside Windows. Avalonia 11.3's X11 backend renders from a sleep loop it
// builds with a fixed 60 (AvaloniaX11Platform.Initialize: new SleepLoopRenderTimer(60)), and nothing in
// X11PlatformOptions changes it, so on a 144 Hz screen scrolling and animations ran at 60. The loop
// reads its interval on every tick, so after setup the interval is set to the fastest refresh XRandR
// reports among the lit screens. Presenting is unchanged: Mesa's GLX keeps its default swap interval
// of 1, so a frame still waits for vblank and nothing tears; with software rendering there is no
// vblank to wait for, and the loop's pace is the only limit. The loop wakes once per frame even when
// nothing changed, as it did at 60: a little more idle CPU on a fast screen, nothing measurable.
// OPENNR_UI_HZ overrides the rate (30 to 500); 60 is the old behaviour.

using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Rendering;

namespace AmdNr.App;

internal static class LinuxFrameRate
{
    public const string WmClass = "OpenNR-Installer";

    public static AppBuilder Configure(AppBuilder builder) =>
        builder.With(new X11PlatformOptions { WmClass = WmClass }).AfterSetup(_ => Apply());

    private static void Apply()
    {
        try
        {
            var hz = int.TryParse(Environment.GetEnvironmentVariable("OPENNR_UI_HZ"), out var forced) ? forced : Refresh();
            // The locator is left out of Avalonia's reference assemblies, though public in the real ones.
            const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic;
            var locator = typeof(AvaloniaLocator).GetProperty("CurrentMutable", any | BindingFlags.Static)?.GetValue(null);
            var timer = typeof(AvaloniaLocator).GetMethod("GetService", any | BindingFlags.Instance, [typeof(Type)])
                ?.Invoke(locator, [typeof(IRenderTimer)]);
            var field = typeof(SleepLoopRenderTimer).GetField("_timeBetweenTicks", any | BindingFlags.Instance);
            if (hz is < 30 or > 500 || timer is not SleepLoopRenderTimer || field is null)
            {
                InstallLog.Append($"{DateTime.Now:s} ui frame rate left at 60 ({hz} Hz, {timer?.GetType().Name})");
                return;
            }
            field.SetValue(timer, TimeSpan.FromSeconds(1.0 / hz));
            InstallLog.Append($"{DateTime.Now:s} ui frame rate {hz} Hz");
        }
        catch (Exception e)
        {
            InstallLog.Append($"{DateTime.Now:s} ui frame rate left at 60: {e.GetType().Name}: {e.Message}");
        }
    }

    /// <summary>The fastest refresh among the screens XRandR has lit, rounded; 0 when it cannot be read.</summary>
    private static unsafe int Refresh()
    {
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero) return 0;
        try
        {
            var res = (ScreenResources*)XRRGetScreenResourcesCurrent(display, XDefaultRootWindow(display));
            if (res == null) return 0;
            var best = 0.0;
            for (var c = 0; c < res->ncrtc; c++)
            {
                var crtc = (CrtcInfo*)XRRGetCrtcInfo(display, (IntPtr)res, res->crtcs[c]);
                if (crtc == null) continue;
                for (var m = 0; m < res->nmode; m++)
                {
                    var mode = res->modes[m];
                    if (crtc->mode == 0 || mode.id != crtc->mode || mode.hTotal == 0 || mode.vTotal == 0) continue;
                    best = Math.Max(best, (double)mode.dotClock / ((double)mode.hTotal * mode.vTotal));
                }
                XRRFreeCrtcInfo((IntPtr)crtc);
            }
            XRRFreeScreenResources((IntPtr)res);
            return (int)Math.Round(best);
        }
        finally { XCloseDisplay(display); }
    }

    // Xrandr.h on x86-64: XID, Time and unsigned long are 8 bytes.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct ScreenResources
    {
        public ulong timestamp, configTimestamp;
        public int ncrtc;
        public ulong* crtcs;
        public int noutput;
        public ulong* outputs;
        public int nmode;
        public ModeInfo* modes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ModeInfo
    {
        public ulong id;
        public uint width, height;
        public ulong dotClock;
        public uint hSyncStart, hSyncEnd, hTotal, hSkew, vSyncStart, vSyncEnd, vTotal;
        public IntPtr name;
        public uint nameLength;
        public ulong modeFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CrtcInfo
    {
        public ulong timestamp;
        public int x, y;
        public uint width, height;
        public ulong mode;
    }

    [DllImport("libX11.so.6")] private static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] private static extern int XCloseDisplay(IntPtr display);
    [DllImport("libX11.so.6")] private static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport("libXrandr.so.2")] private static extern IntPtr XRRGetScreenResourcesCurrent(IntPtr display, IntPtr window);
    [DllImport("libXrandr.so.2")] private static extern IntPtr XRRGetCrtcInfo(IntPtr display, IntPtr resources, ulong crtc);
    [DllImport("libXrandr.so.2")] private static extern void XRRFreeCrtcInfo(IntPtr info);
    [DllImport("libXrandr.so.2")] private static extern void XRRFreeScreenResources(IntPtr resources);
}
