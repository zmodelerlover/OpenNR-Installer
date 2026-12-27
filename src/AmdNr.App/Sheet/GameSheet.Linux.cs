// The Linux part of a game's page: how the game is started so that Wine loads OptiScaler (LaunchCard), and Play
// through the launcher the game came from, since a Windows executable does not start by itself there.

using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    /// <summary>An RX 9000 on Linux, which gets the kernels made for Mesa's RADV.</summary>
    private bool Radv => Host.Linux && Rdna4;

    private bool OpenSrAco => !Host.Linux && Rdna4;

    /// <summary>Read off the UI thread: it opens the launchers' files and the game's prefix.</summary>
    private async void ShowLaunch(GameCard card)
    {
        if (!Host.Linux) return;
        var target = TargetFor(card);
        LaunchSetup? setup = null;
        try { setup = await Task.Run(() => Work.LaunchSetupOf(target)); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InstallException) { }
        if (_card == card) LaunchBox.Show(setup);
    }

    /// <summary>The address that starts the game in its launcher, or null for a game no launcher here knows.</summary>
    private static string? LauncherLink(GameCard card) =>
        LinuxGames.For(card.Path) is { Id: { Length: > 0 } id } game
            ? game.Launcher switch
            {
                LinuxLauncher.Steam => $"steam://rungameid/{id}",
                LinuxLauncher.Heroic => $"heroic://launch/{id}",
                LinuxLauncher.Lutris => $"lutris:{id}",
                LinuxLauncher.Bottles => $"bottles:run/{Uri.EscapeDataString(id.Split('/')[0])}/{Uri.EscapeDataString(id[(id.IndexOf('/') + 1)..])}",
                _ => null,
            }
            : null;
}
