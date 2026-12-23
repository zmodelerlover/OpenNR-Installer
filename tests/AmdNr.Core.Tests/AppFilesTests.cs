using System.Runtime.InteropServices;
using AmdNr.App;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>settings.json: the games a person took out of the list are in it, and nothing brings them back.</summary>
public class AppFilesTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr security);

    private static readonly string File = Path.Combine(AppPaths.Root, "settings.json");

    private static void Fresh() => new Settings { SetupDone = true, Ignored = [new IgnoredGame { Path = @"C:\Game", Name = "Game" }] }.Save();

    /// <summary>A write over the old file, cut off in the middle, left half of it, which reads as nothing at all. A second name
    /// for the old file sees such a write.</summary>
    [Fact]
    public void AreReplacedInOneStep()
    {
        Fresh();
        var before = System.IO.File.ReadAllBytes(File);
        var link = Path.Combine(Fixture.Temp("settings-link"), "link.json");
        Assert.True(CreateHardLinkW(link, File, IntPtr.Zero));
        var settings = Settings.Load();
        settings.TourDone = true;
        settings.Save();
        Assert.Equal(before, System.IO.File.ReadAllBytes(link));
        Assert.True(Settings.Load() is { SetupDone: true, TourDone: true, Ignored: [{ Name: "Game" }] });
    }

    /// <summary>Read while another program had it, it came back as the defaults, and the next choice saved them.</summary>
    [Fact]
    public void AreNotSavedOverWhenTheyCouldNotBeRead()
    {
        Fresh();
        Settings settings;
        using (new FileStream(File, FileMode.Open, FileAccess.Read, FileShare.None)) settings = Settings.Load();
        settings.TourDone = true;
        settings.Save();
        Assert.True(Settings.Load() is { SetupDone: true, Ignored: [{ Name: "Game" }] });
    }
}
