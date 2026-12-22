using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace AmdNr.App;

/// <summary>.NET aborts the process at the first hash or TLS call when it finds no OpenSSL it can load: Fedora 45 has
/// only OpenSSL 4, which .NET 10 takes from 10.0.15 on. Asked before anything needs it, so the app can say what to
/// install. The answer is .NET's own (it tries the names it knows and does not abort), so an update of .NET that takes
/// another OpenSSL needs nothing here.</summary>
public static class LinuxOpenSsl
{
    public const string Command = "sudo dnf install openssl3-libs";

    [DllImport("libSystem.Security.Cryptography.Native.OpenSsl")] private static extern int CryptoNative_OpenSslAvailable();

    public static bool Missing { get; private set; }

    public static bool IsMissing() => Missing = CryptoNative_OpenSslAvailable() == 0;

    /// <summary>The only window of a start without it.</summary>
    public static Window Notice() => ChoiceDialog.Build(null, Ui.Text("Str.OpenSslTitle"), Ui.Text("Str.OpenSslBody"),
        [("close", Ui.Text("Str.Close"), "")], [Command], "close").Window;

    public static void Say()
    {
        Console.Error.WriteLine("OpenNR Installer needs OpenSSL 3 (libssl.so.3), and this system does not have it.");
        Console.Error.WriteLine($"Install it beside the OpenSSL you have and start the installer again. On Fedora: {Command}");
        Console.Error.WriteLine("On another distribution, install the package that has libssl.so.3.");
    }
}
