namespace AmdNr.Core;

/// <summary>When the first-run tour is offered. Only to someone new: a settings file that already
/// remembers a version belongs to a person who has used the installer before, and an update is not
/// the moment to walk them through it. Replaying it from Settings does not ask.</summary>
public static class FirstRunTour
{
    public static bool Due(bool tourDone, string? seenVersion) => !tourDone && seenVersion is null;
}
