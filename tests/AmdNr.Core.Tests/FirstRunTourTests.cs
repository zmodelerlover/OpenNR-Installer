namespace AmdNr.Core.Tests;

public sealed class FirstRunTourTests
{
    [Fact]
    public void ANewInstallGetsTheTourOnce()
    {
        Assert.True(FirstRunTour.Due(tourDone: false, seenVersion: null));
        Assert.False(FirstRunTour.Due(tourDone: true, seenVersion: null));
    }

    [Fact]
    public void SomeoneWhoRanAnEarlierVersionDoesNotGetItOnUpdate()
    {
        Assert.False(FirstRunTour.Due(tourDone: false, seenVersion: "0.8.9"));
        Assert.False(FirstRunTour.Due(tourDone: true, seenVersion: "1.0.3"));
    }
}
