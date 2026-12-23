using AmdNr.Core;

namespace AmdNr.Core.Tests;

public class CoverCacheTests
{
    [Fact]
    public void APictureKeptByItsWholePathIsFoundAfterTheDataFolderMoved()
    {
        var name = Guid.NewGuid().ToString("N") + ".png";
        var now = Path.Combine(CoverCache.Folder, "custom", name);
        Directory.CreateDirectory(Path.GetDirectoryName(now)!);
        File.WriteAllText(now, "picked");
        Assert.Equal(now, CoverCache.Picked(now));
        Assert.Equal(now, CoverCache.Picked(Path.Combine(Fixture.Temp("cover-old"), "cache", "covers", "custom", name)));
        File.Delete(now);
        Assert.Null(CoverCache.Picked(now));
        Assert.Null(CoverCache.Picked(null));
    }

    [Fact]
    public void AGameIsLookedUpByItsNameTheNameBeforeADashAndAFolderThatIsNotPlumbing()
    {
        Assert.Equal(["Cyberpunk 2077 - REDmod", "Cyberpunk 2077", "Satisfactory"],
            CoverCache.Titles("Cyberpunk 2077 - REDmod", @"E:\Games\Satisfactory"));
        Assert.Equal(["Crimson Desert"], CoverCache.Titles("bin64", @"E:\Games\Crimson Desert\bin64")[1..]);
        // The same title twice is looked up once.
        Assert.Equal(["Red Dead Redemption"], CoverCache.Titles("Red Dead Redemption", @"E:\Games\Red Dead Redemption"));
    }

    [Fact]
    public void AStorePageRenamedForAReReleaseStillMatchesButNothingLooser()
    {
        Assert.Equal(CoverCache.Bare("Crimson Desert"), CoverCache.Bare("Crimson Desert Enhanced"));
        Assert.NotEqual(CoverCache.Bare("Crimson Desert"), CoverCache.Bare("Crimson Desert Enhanced: Charting the Unknown"));
        Assert.NotEqual(CoverCache.Bare("Red Dead Redemption"), CoverCache.Bare("Red Dead Redemption 2"));
    }

    [Fact]
    public void TheApiDatabaseGivesTheSteamAppIdOfAnExactTitle()
    {
        var db = ApiDatabase.Parse("{\"schema\":1,\"games\":{\"steam:1091500\":{\"t\":\"Cyberpunk 2077\",\"api\":[\"D3D12\"]}}}");
        Assert.Equal("1091500", db.SteamAppIdFor("CYBERPUNK 2077"));
        Assert.Null(db.SteamAppIdFor("Cyberpunk"));
    }
}
